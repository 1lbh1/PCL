''' <summary>
''' 服务器直连：解析服务器状态、按服务器版本自动装版本、写入多人游戏列表。
''' </summary>
Public Module ModServerLink

    ''' <summary>
    ''' 解析结果。
    ''' </summary>
    Public Class ServerLinkInfo
        Public Address As String = ""
        Public VersionName As String = ""
        Public Motd As String = ""
        Public Online As Integer = 0
        Public MaxPlayers As Integer = 0
        Public Loader As String = "原版"
        Public LoaderVersion As String = ""
        Public Mods As New List(Of String)
        Public OnlineMode As Integer = -1 ' 正版验证：-1 未知，0 关闭（离线可进），1 开启（online-mode=true）
    End Class

    ''' <summary>
    ''' 解析 host:port。
    ''' </summary>
    ''' <summary>
    ''' 查 _minecraft._tcp 的 SRV 记录，返回 {目标主机, 端口}；查不到返回 Nothing。
    ''' </summary>
    Private Function DnsSrvLookup(QueryName As String) As String()
        Try
            Dim Servers As New List(Of Net.IPAddress)
            For Each Nic As Net.NetworkInformation.NetworkInterface In Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                If Nic.OperationalStatus <> Net.NetworkInformation.OperationalStatus.Up Then Continue For
                If Nic.NetworkInterfaceType = Net.NetworkInformation.NetworkInterfaceType.Loopback Then Continue For
                For Each Address As Net.IPAddress In Nic.GetIPProperties().DnsAddresses
                    If Address.AddressFamily = Net.Sockets.AddressFamily.InterNetwork AndAlso Not Servers.Contains(Address) Then Servers.Add(Address)
                Next
            Next
            If Servers.Count = 0 Then Return Nothing
            Dim Query As Byte() = BuildDnsQuery(QueryName)
            For Each Server As Net.IPAddress In Servers
                Try
                    Using Udp As New Net.Sockets.UdpClient()
                        Udp.Client.ReceiveTimeout = 2000
                        Udp.Connect(Server, 53)
                        Udp.Send(Query, Query.Length)
                        Dim Remote As New Net.IPEndPoint(Net.IPAddress.Any, 0)
                        Dim Resp As Byte() = Udp.Receive(Remote)
                        Dim Found As String() = ParseSrvAnswer(Resp)
                        If Found IsNot Nothing Then Return Found
                    End Using
                Catch ex As Exception
                    Logger.Info($"SRV 查询失败（DNS {Server}）：{ex.Message}")
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, "SRV 查询出错")
        End Try
        Return Nothing
    End Function

    Private Function BuildDnsQuery(QueryName As String) As Byte()
        Dim Buf As New List(Of Byte)
        Buf.Add(&H1A) : Buf.Add(&H2B) '随机的事务 ID
        Buf.Add(&H1) : Buf.Add(&H0) '标准查询，递归
        Buf.Add(0) : Buf.Add(1) '一个问题
        For i As Integer = 1 To 6
            Buf.Add(0) '回答/授权/附加都为 0
        Next
        For Each Part As String In QueryName.TrimEnd("."c).Split("."c)
            Buf.Add(CByte(Part.Length))
            For Each Ch As Char In Part.ToCharArray()
                Buf.Add(CByte(AscW(Ch)))
            Next
        Next
        Buf.Add(0) '名字结束
        Buf.Add(0) : Buf.Add(33) 'QTYPE = SRV
        Buf.Add(0) : Buf.Add(1) 'QCLASS = IN
        Return Buf.ToArray()
    End Function

    Private Function ParseSrvAnswer(Data As Byte()) As String()
        If Data Is Nothing OrElse Data.Length < 12 Then Return Nothing
        Dim QuestionCount As Integer = ReadU16(Data, 4)
        Dim AnswerCount As Integer = ReadU16(Data, 6)
        Dim Offset As Integer = 12
        For i As Integer = 1 To QuestionCount
            DnsReadName(Data, Offset)
            Offset += 4
        Next
        For i As Integer = 1 To AnswerCount
            DnsReadName(Data, Offset)
            If Offset + 10 > Data.Length Then Exit For
            Dim RecordType As Integer = ReadU16(Data, Offset) : Offset += 2
            Offset += 2 'Class
            Offset += 4 'TTL
            Dim DataLength As Integer = ReadU16(Data, Offset) : Offset += 2
            If Offset + DataLength > Data.Length Then Exit For
            If RecordType = 33 AndAlso DataLength >= 7 Then
                Dim TargetPort As Integer = ReadU16(Data, Offset + 4)
                Dim TargetPos As Integer = Offset + 6
                Dim Target As String = DnsReadName(Data, TargetPos)
                If Target <> "" Then Return {Target, TargetPort.ToString()}
            End If
            Offset += DataLength
        Next
        Return Nothing
    End Function

    Private Function ReadU16(Data As Byte(), Offset As Integer) As Integer
        Return (CInt(Data(Offset)) << 8) Or CInt(Data(Offset + 1))
    End Function

    ''' <summary>
    ''' 读 DNS 名字，支持压缩指针。
    ''' </summary>
    Private Function DnsReadName(Data As Byte(), ByRef Offset As Integer) As String
        Dim Parts As New List(Of String)
        Dim Jumped As Boolean = False
        Dim ReturnOffset As Integer = Offset
        Dim Guard As Integer = 0
        While Offset < Data.Length
            Guard += 1
            If Guard > 64 Then Exit While
            Dim Length As Integer = CInt(Data(Offset))
            If Length = 0 Then
                Offset += 1
                Exit While
            End If
            If (Length And &HC0) = &HC0 Then
                If Offset + 1 >= Data.Length Then Exit While
                Dim Pointer As Integer = ((Length And &H3F) << 8) Or CInt(Data(Offset + 1))
                If Not Jumped Then ReturnOffset = Offset + 2
                Offset = Pointer
                Jumped = True
                Continue While
            End If
            Dim Label As New Text.StringBuilder()
            For i As Integer = 0 To Length - 1
                If Offset + 1 + i >= Data.Length Then Exit For
                Label.Append(ChrW(Data(Offset + 1 + i)))
            Next
            Parts.Add(Label.ToString())
            Offset += Length + 1
        End While
        If Jumped Then Offset = ReturnOffset
        Return String.Join(".", Parts)
    End Function

    Private Function SplitAddress(Address As String) As String()
        Dim Addr As String = Address.Trim().Replace(" ", "")
        If Addr.ToLower().StartsWith("mc://") Then Addr = Addr.Substring(5)
        Dim Host As String = Addr
        Dim Port As Integer = 25565
        Dim Explicit As Boolean = False
        If Addr.Contains(":") Then
            Dim Idx As Integer = Addr.LastIndexOf(":"c)
            Dim PortText As String = Addr.Substring(Idx + 1)
            If Integer.TryParse(PortText, Port) AndAlso Port > 0 AndAlso Port < 65536 Then
                Host = Addr.Substring(0, Idx)
                Explicit = True
            Else
                Port = 25565
            End If
        End If
        Return {Host, Port.ToString(), If(Explicit, "1", "")}
    End Function

    ''' <summary>
    ''' 查询服务器状态。连不上、超时、返回格式不对都会抛出异常。
    ''' </summary>
    Public Function ServerLinkPing(Address As String) As ServerLinkInfo
        Dim Parts As String() = SplitAddress(Address)
        Dim Host As String = Parts(0)
        Dim Port As Integer = CInt(Parts(1))
        Dim ExplicitPort As Boolean = Parts(2) = "1"
        If Host = "" Then Throw New Exception("服务器地址是空的")

        '很多服务器只挂 SRV 记录（不带端口的那种域名），系统解析不了 A 记录，所以要自己查 SRV
        Dim TargetHost As String = Host
        Dim TargetPort As Integer = Port
        If Not ExplicitPort Then
            Dim Srv As String() = DnsSrvLookup("_minecraft._tcp." & Host)
            If Srv IsNot Nothing AndAlso Srv(0) <> "" Then
                TargetHost = Srv(0)
                TargetPort = CInt(Srv(1))
                Logger.Info($"域名 {Host} 的 SRV 指向 {TargetHost}:{TargetPort}")
            End If
        End If

        Dim Result As New ServerLinkInfo With {.Address = Address.Trim()}
        Dim ProtocolHint As Integer = 0
        Using Client As New Net.Sockets.TcpClient()
            Dim Ar As IAsyncResult = Client.BeginConnect(TargetHost, TargetPort, Nothing, Nothing)
            If Not Ar.AsyncWaitHandle.WaitOne(7000) Then
                Throw New Exception($"连不上 {Host}：服务器可能没有开机，或者域名已经改名")
            End If
            Try
                Client.EndConnect(Ar)
            Catch ex As Exception
                Throw New Exception($"连不上 {Host}：域名解析不到地址或端口没开（{TargetHost}:{TargetPort}），服务器可能处于休眠状态或已经改名", ex)
            End Try
            Client.ReceiveTimeout = 8000
            Client.SendTimeout = 8000
            Dim Stream As Net.Sockets.NetworkStream = Client.GetStream()

            '握手包：协议版本 767（1.21.1），下一状态为 1（状态查询）
            Dim Body As New List(Of Byte)
            Body.AddRange(VarIntBytes(0))
            Body.AddRange(VarIntBytes(767))
            Body.AddRange(NetStringBytes(Host))
            Body.Add(CByte((TargetPort >> 8) And &HFF))
            Body.Add(CByte(TargetPort And &HFF))
            Body.AddRange(VarIntBytes(1))
            WritePacket(Stream, Body)
            '状态请求
            WritePacket(Stream, New List(Of Byte) From {CByte(0)})

            ReadVarInt(Stream) '总长度，用不上
            ReadVarInt(Stream) '包 ID，应为 0
            Dim JsonText As String = ReadNetString(Stream)
            If JsonText.Trim() = "" Then Throw New Exception("服务器返回了空内容，不是正常的 Minecraft 服务器")

            Dim O As JObject
            Try
                O = JObject.Parse(JsonText)
            Catch ex As Exception
                Throw New Exception("服务器返回的不是正常的 Minecraft 状态信息，可能没开机或者地址不对", ex)
            End Try
            If O("version") Is Nothing Then Throw New Exception("服务器返回里没有版本信息，可能没开机或者地址不对")

            Result.VersionName = If(O("version")("name"), New JValue("")).ToString
            ProtocolHint = 0
            Integer.TryParse(If(O("version")("protocol"), New JValue(0)).ToString, ProtocolHint)
            If O("players") IsNot Nothing Then
                Result.Online = Val(If(O("players")("online"), New JValue(0)).ToString)
                Result.MaxPlayers = Val(If(O("players")("max"), New JValue(0)).ToString)
            End If
            Dim Desc As JToken = O("description")
            If Desc IsNot Nothing Then
                If Desc.Type = JTokenType.String Then
                    Result.Motd = Desc.ToString
                Else
                    Result.Motd = MotdText(Desc)
                End If
            End If

            'Forge / NeoForge 会在状态里带上模组清单，原版和 Fabric 一般没有
            Dim ModInfo As JToken = O("modinfo")
            If ModInfo IsNot Nothing Then
                Dim ModList As JToken = ModInfo("modList")
                If ModList IsNot Nothing Then
                    For Each Item As JToken In ModList
                        Dim ModId As String = If(Item("modid"), New JValue("")).ToString
                        Dim ModVer As String = If(Item("version"), New JValue("")).ToString
                        If ModId <> "" Then Result.Mods.Add(ModId & " " & ModVer)
                        If ModId = "neoforge" Then
                            Result.Loader = "NeoForge"
                            Result.LoaderVersion = ModVer
                        ElseIf ModId = "forge" AndAlso Result.Loader <> "NeoForge" Then
                            Result.Loader = "Forge"
                            Result.LoaderVersion = ModVer
                        End If
                    Next
                End If
                If Result.Loader = "原版" AndAlso If(ModInfo("type"), New JValue("")).ToString = "FML" Then Result.Loader = "Forge"
            End If
        End Using
        '登录握手试探正版验证：失败不影响状态解析
        Try
            Result.OnlineMode = ServerLinkLoginProbe(Address, ProtocolHint)
        Catch ex As Exception
            Logger.Info($"正版验证试探失败：{ex.Message}")
        End Try
        Return Result
    End Function

    ''' <summary>
    ''' 登录握手试探：用随机假名连一下服务端，看它要不要加密，从而判断正版验证是否开启。
    ''' 返回 -1 未知、0 关闭（离线可进）、1 开启（online-mode=true）。
    ''' </summary>
    Public Function ServerLinkLoginProbe(Address As String, ProtocolHint As Integer) As Integer
        Dim Parts As String() = SplitAddress(Address)
        Dim Host As String = Parts(0)
        Dim Port As Integer = CInt(Parts(1))
        Dim ExplicitPort As Boolean = Parts(2) = "1"
        If Host = "" Then Return -1

        Dim TargetHost As String = Host
        Dim TargetPort As Integer = Port
        If Not ExplicitPort Then
            Try
                Dim Srv As String() = DnsSrvLookup("_minecraft._tcp." & Host)
                If Srv IsNot Nothing AndAlso Srv(0) <> "" Then
                    TargetHost = Srv(0)
                    TargetPort = CInt(Srv(1))
                End If
            Catch ex As Exception
            End Try
        End If

        Dim Candidates As New List(Of Integer)
        If ProtocolHint > 0 Then Candidates.Add(ProtocolHint)
        For Each P As Integer In New Integer() {777, 769, 767, 47}
            If Not Candidates.Contains(P) Then Candidates.Add(P)
        Next

        Dim Offline As Boolean = False
        For Each Protocol As Integer In Candidates
            Dim State As Integer = LoginProbeOnce(TargetHost, TargetPort, Host, Protocol)
            If State = 1 Then Return 1
            If State = 0 Then Offline = True
        Next
        If Offline Then Return 0
        Return -1
    End Function

    ''' <summary>
    ''' 单个协议号的登录试探。返回 1=要求加密（正版验证开）、0=进入登录流程（离线可进）、-1=没探出来。
    ''' </summary>
    Private Function LoginProbeOnce(TargetHost As String, TargetPort As Integer, HostForHandshake As String, Protocol As Integer) As Integer
        Try
            Using Client As New Net.Sockets.TcpClient()
                Dim Ar As IAsyncResult = Client.BeginConnect(TargetHost, TargetPort, Nothing, Nothing)
                If Not Ar.AsyncWaitHandle.WaitOne(4000) Then Return -1
                Try
                    Client.EndConnect(Ar)
                Catch ex As Exception
                    Return -1
                End Try
                Client.ReceiveTimeout = 4000
                Client.SendTimeout = 4000
                Dim Stream As Net.Sockets.NetworkStream = Client.GetStream()

                '握手：下一状态 2（登录）
                Dim Handshake As New List(Of Byte)
                Handshake.AddRange(VarIntBytes(0))
                Handshake.AddRange(VarIntBytes(Protocol))
                Handshake.AddRange(NetStringBytes(HostForHandshake))
                Handshake.Add(CByte((TargetPort >> 8) And &HFF))
                Handshake.Add(CByte(TargetPort And &HFF))
                Handshake.AddRange(VarIntBytes(2))
                WritePacket(Stream, Handshake)

                '登录开始：随机假名 + 16 字节空 UUID
                Dim FakeName As String = "Probe" & (Environment.TickCount Mod 1000).ToString("000")
                Dim Login As New List(Of Byte)
                Login.AddRange(VarIntBytes(0))
                Login.AddRange(NetStringBytes(FakeName))
                For i As Integer = 1 To 16
                    Login.Add(0)
                Next
                WritePacket(Stream, Login)

                '读第一个响应包：0x01 要求加密 / 0x03 设置压缩（已接受登录）/ 0x00 被踢出
                Dim PacketId As Integer
                Try
                    ReadVarInt(Stream) '包长度
                    PacketId = ReadVarInt(Stream)
                Catch ex As Exception
                    Return -1
                End Try
                If PacketId = 1 Then Return 1
                If PacketId = 3 OrElse PacketId = 2 Then Return 0
                Return -1
            End Using
        Catch ex As Exception
            Return -1
        End Try
    End Function

    Private Function MotdText(Token As JToken) As String
        Dim Builder As New Text.StringBuilder()
        Dim Own As JToken = Token("text")
        If Own IsNot Nothing Then Builder.Append(Own.ToString())
        Dim Extra As JToken = Token("extra")
        If Extra IsNot Nothing Then
            For Each Child As JToken In Extra
                Builder.Append(MotdText(Child))
            Next
        End If
        Return Builder.ToString()
    End Function

    ' ———— Minecraft 状态协议的最小实现 ————

    Private Function VarIntBytes(Value As Integer) As Byte()
        Dim Buf As New List(Of Byte)
        Dim V As Integer = Value
        Do
            Dim B As Byte = CByte(V And &H7F)
            V = V >> 7
            If V <> 0 Then B = B Or CByte(&H80)
            Buf.Add(B)
        Loop While V <> 0
        Return Buf.ToArray()
    End Function

    Private Function NetStringBytes(Text As String) As Byte()
        Dim Encoded As Byte() = System.Text.Encoding.UTF8.GetBytes(Text)
        Dim Buf As New List(Of Byte)
        Buf.AddRange(VarIntBytes(Encoded.Length))
        Buf.AddRange(Encoded)
        Return Buf.ToArray()
    End Function

    Private Sub WritePacket(Stream As IO.Stream, Body As List(Of Byte))
        Dim All As New List(Of Byte)
        All.AddRange(VarIntBytes(Body.Count))
        All.AddRange(Body)
        Stream.Write(All.ToArray(), 0, All.Count)
    End Sub

    Private Function ReadVarInt(Stream As IO.Stream) As Integer
        Dim Result As Integer = 0
        Dim Shift As Integer = 0
        Do
            Dim B As Integer = Stream.ReadByte()
            If B < 0 Then Throw New Exception("服务器提前断开了连接")
            Result = Result Or ((B And &H7F) << Shift)
            Shift += 7
            If (B And &H80) = 0 Then Exit Do
            If Shift > 35 Then Throw New Exception("服务器返回的数据格式不对")
        Loop
        Return Result
    End Function

    Private Function ReadNetString(Stream As IO.Stream) As String
        Dim Length As Integer = ReadVarInt(Stream)
        Dim Buf(Length - 1) As Byte
        Dim ReadCount As Integer = 0
        While ReadCount < Length
            Dim Got As Integer = Stream.Read(Buf, ReadCount, Length - ReadCount)
            If Got <= 0 Then Throw New Exception("读取服务器状态时连接中断")
            ReadCount += Got
        End While
        Return System.Text.Encoding.UTF8.GetString(Buf)
    End Function

    ''' <summary>
    ''' 把服务器加进多人游戏列表。Folder 传版本文件夹（隔离时）或 MC 根目录。
    ''' </summary>
    Public Function ServerListAdd(Name As String, Ip As String, Folder As String) As Boolean
        If Folder Is Nothing Then Return False
        If Not IO.Directory.Exists(Folder) Then IO.Directory.CreateDirectory(Folder)
        Dim Path As String = IO.Path.Combine(Folder, "servers.dat")
        Dim Items As New List(Of KeyValuePair(Of String, String))
        If IO.File.Exists(Path) Then
            Try
                Items = NbtReadServers(Path)
            Catch ex As Exception
                Logger.Warn(ex, "读取 servers.dat 失败，将重建")
                Items = New List(Of KeyValuePair(Of String, String))
            End Try
        End If
        '同一个地址就更新名字，不重复添加
        Dim Found As Boolean = False
        For i As Integer = 0 To Items.Count - 1
            If Items(i).Key = Ip Then
                Items(i) = New KeyValuePair(Of String, String)(Ip, Name)
                Found = True
            End If
        Next
        If Not Found Then Items.Add(New KeyValuePair(Of String, String)(Ip, Name))
        ' 保持兼容：旧版游戏（1.20.2 之前）的 servers.dat 是 GZip，1.20.2 起的新版游戏改为未压缩 NBT
        NbtWriteServers(Path, Items, ShouldUseGzipServers(Folder))
        Return True
    End Function

    ''' <summary>
    ''' 判断写入 servers.dat 时是否应使用 GZip 压缩。
    ''' 1.20.2 之前（releaseTime 早于 2023-09-21）用 GZip；新版及无法识别版本时一律写未压缩 NBT（新版游戏只用 NbtIo.read 读未压缩格式）。
    ''' </summary>
    Friend Function ShouldUseGzipServers(Folder As String) As Boolean
        Try
            If Folder IsNot Nothing AndAlso IO.Directory.Exists(Folder) Then
                For Each JsonPath In IO.Directory.EnumerateFiles(Folder, "*.json")
                    Try
                        Dim Obj As JObject = JObject.Parse(IO.File.ReadAllText(JsonPath))
                        Dim Rt As Date
                        If Date.TryParse(Obj("releaseTime")?.ToString(), Rt) Then
                            Return Rt < New Date(2023, 9, 21)
                        End If
                    Catch
                    End Try
                Next
            End If
        Catch
        End Try
        Return False
    End Function

    ' ———— 极简 NBT：只关心 servers 里的 ip / name ————

    ''' <summary>
    ''' 判断文件是否为 GZip 格式（看开头两个字节 1F 8B）。
    ''' </summary>
    Friend Function IsGzipFile(Path As String) As Boolean
        If Not IO.File.Exists(Path) Then Return False
        Using Fs As IO.Stream = IO.File.OpenRead(Path)
            Return IsGzipStream(Fs)
        End Using
    End Function

    Private Function IsGzipStream(Fs As IO.Stream) As Boolean
        If Not Fs.CanSeek OrElse Fs.Length < 2 Then Return False
        Dim Pos As Long = Fs.Position
        Dim B0 As Integer = Fs.ReadByte()
        Dim B1 As Integer = Fs.ReadByte()
        Fs.Position = Pos
        Return B0 = &H1F AndAlso B1 = &H8B
    End Function

    ''' <summary>
    ''' 读取 servers.dat，同时兼容未压缩（新版游戏写入）和 GZip 压缩（旧版游戏写入）两种格式。
    ''' </summary>
    Friend Function NbtReadServers(Path As String) As List(Of KeyValuePair(Of String, String))
        Dim Items As New List(Of KeyValuePair(Of String, String))
        Using Fs As IO.Stream = IO.File.OpenRead(Path)
            Dim Src As IO.Stream = Fs
            Try
                If IsGzipStream(Fs) Then Src = New IO.Compression.GZipStream(Fs, IO.Compression.CompressionMode.Decompress)
                Using Br As New IO.BinaryReader(Src)
                    If Br.ReadByte() <> 10 Then Return Items
                    NbtReadName(Br)
                    While True
                        Dim TagType As Byte = Br.ReadByte()
                        If TagType = 0 Then Exit While
                        Dim TagName As String = NbtReadName(Br)
                        If TagType = 9 AndAlso TagName = "servers" Then
                            Dim ElemType As Byte = Br.ReadByte()
                            Dim Count As Integer = NbtReadInt32BE(Br)
                            For i As Integer = 1 To Count
                                If ElemType = 10 Then
                                    Dim Ip As String = "", SName As String = ""
                                    While True
                                        Dim T As Byte = Br.ReadByte()
                                        If T = 0 Then Exit While
                                        Dim N As String = NbtReadName(Br)
                                        If T = 8 Then
                                            Dim V As String = NbtReadStringValue(Br)
                                            If N = "ip" Then Ip = V
                                            If N = "name" Then SName = V
                                        Else
                                            NbtSkip(Br, T)
                                        End If
                                    End While
                                    If Ip <> "" Then Items.Add(New KeyValuePair(Of String, String)(Ip, If(SName = "", Ip, SName)))
                                Else
                                    NbtSkip(Br, ElemType)
                                End If
                            Next
                        Else
                            NbtSkip(Br, TagType)
                        End If
                    End While
                End Using
            Finally
                If Not ReferenceEquals(Src, Fs) Then Src.Dispose()
            End Try
        End Using
        Return Items
    End Function

    'NBT 规定多字节整数一律为大端序（与 Java DataInputStream 一致），
    '不能直接用 BinaryReader.ReadInt16/ReadInt32（那是小端序，会把长度读反导致越界或解析错位）
    Private Function NbtReadUInt16BE(Br As IO.BinaryReader) As Integer
        Dim B0 As Integer = Br.ReadByte()
        Dim B1 As Integer = Br.ReadByte()
        If B0 < 0 OrElse B1 < 0 Then Throw New IO.EndOfStreamException()
        Return (B0 << 8) Or B1
    End Function

    Private Function NbtReadInt32BE(Br As IO.BinaryReader) As Integer
        Dim B0 As Integer = Br.ReadByte()
        Dim B1 As Integer = Br.ReadByte()
        Dim B2 As Integer = Br.ReadByte()
        Dim B3 As Integer = Br.ReadByte()
        If B0 < 0 OrElse B1 < 0 OrElse B2 < 0 OrElse B3 < 0 Then Throw New IO.EndOfStreamException()
        Return (B0 << 24) Or (B1 << 16) Or (B2 << 8) Or B3
    End Function

    Private Sub NbtSkipBytes(Br As IO.BinaryReader, Count As Integer)
        If Count <= 0 Then Return
        Dim Buf(8191) As Byte
        While Count > 0
            Dim Want As Integer = Math.Min(Count, Buf.Length)
            Dim Got As Integer = Br.Read(Buf, 0, Want)
            If Got <= 0 Then Throw New IO.EndOfStreamException()
            Count -= Got
        End While
    End Sub

    Private Function NbtReadName(Br As IO.BinaryReader) As String
        Dim Length As Integer = NbtReadUInt16BE(Br)
        If Length = 0 Then Return ""
        Dim Buf(Length - 1) As Byte
        Dim ReadCount As Integer = 0
        While ReadCount < Length
            Dim Got As Integer = Br.Read(Buf, ReadCount, Length - ReadCount)
            If Got <= 0 Then Throw New IO.EndOfStreamException()
            ReadCount += Got
        End While
        Return System.Text.Encoding.UTF8.GetString(Buf)
    End Function

    Private Function NbtReadStringValue(Br As IO.BinaryReader) As String
        Dim Length As Integer = NbtReadUInt16BE(Br)
        If Length = 0 Then Return ""
        Dim Buf(Length - 1) As Byte
        Dim ReadCount As Integer = 0
        While ReadCount < Length
            Dim Got As Integer = Br.Read(Buf, ReadCount, Length - ReadCount)
            If Got <= 0 Then Throw New IO.EndOfStreamException()
            ReadCount += Got
        End While
        Return System.Text.Encoding.UTF8.GetString(Buf)
    End Function

    Private Sub NbtSkip(Br As IO.BinaryReader, TagType As Byte)
        Select Case TagType
            Case 1
                If Br.ReadByte() < 0 Then Throw New IO.EndOfStreamException()
            Case 2
                NbtSkipBytes(Br, 2)
            Case 3, 5
                NbtSkipBytes(Br, 4)
            Case 4, 6
                NbtSkipBytes(Br, 8)
            Case 7
                NbtSkipBytes(Br, NbtReadInt32BE(Br))
            Case 8
                NbtReadStringValue(Br)
            Case 9
                Dim ElemType As Byte = Br.ReadByte()
                Dim Count As Integer = NbtReadInt32BE(Br)
                For i As Integer = 1 To Count
                    NbtSkip(Br, ElemType)
                Next
            Case 10
                While True
                    Dim T As Byte = Br.ReadByte()
                    If T = 0 Then Exit While
                    NbtReadName(Br)
                    NbtSkip(Br, T)
                End While
            Case 11
                NbtSkipBytes(Br, NbtReadInt32BE(Br) * 4)
            Case 12
                NbtSkipBytes(Br, NbtReadInt32BE(Br) * 8)
        End Select
    End Sub

    Friend Sub NbtWriteServers(Path As String, Items As List(Of KeyValuePair(Of String, String)), Optional Compressed As Boolean = False)
        Using Fs As IO.Stream = IO.File.Create(Path)
            Dim Dst As IO.Stream = Fs
            Try
                If Compressed Then Dst = New IO.Compression.GZipStream(Fs, IO.Compression.CompressionMode.Compress)
                Using Bw As New IO.BinaryWriter(Dst)
                    Bw.Write(CByte(10)) 'ROOT: TAG_Compound
                    NbtWriteName(Bw, "")
                    Bw.Write(CByte(9)) 'TAG_List
                    NbtWriteName(Bw, "servers")
                    Bw.Write(CByte(10)) '元素类型：TAG_Compound
                    NbtWriteInt32BE(Bw, Items.Count)
                    For Each Item As KeyValuePair(Of String, String) In Items
                        Bw.Write(CByte(8))
                        NbtWriteName(Bw, "ip")
                        NbtWriteStringValue(Bw, Item.Key)
                        Bw.Write(CByte(8))
                        NbtWriteName(Bw, "name")
                        NbtWriteStringValue(Bw, Item.Value)
                        Bw.Write(CByte(0))
                    Next
                    Bw.Write(CByte(0)) '根结束
                End Using
            Finally
                If Not ReferenceEquals(Dst, Fs) Then Dst.Dispose()
            End Try
        End Using
    End Sub

    Private Sub NbtWriteUInt16BE(Bw As IO.BinaryWriter, Value As Integer)
        Bw.Write(CByte((Value >> 8) And &HFF))
        Bw.Write(CByte(Value And &HFF))
    End Sub

    Private Sub NbtWriteInt32BE(Bw As IO.BinaryWriter, Value As Integer)
        Bw.Write(CByte((Value >> 24) And &HFF))
        Bw.Write(CByte((Value >> 16) And &HFF))
        Bw.Write(CByte((Value >> 8) And &HFF))
        Bw.Write(CByte(Value And &HFF))
    End Sub

    Private Sub NbtWriteName(Bw As IO.BinaryWriter, Name As String)
        Dim Bytes As Byte() = System.Text.Encoding.UTF8.GetBytes(Name)
        NbtWriteUInt16BE(Bw, Bytes.Length)
        Bw.Write(Bytes)
    End Sub

    Private Sub NbtWriteStringValue(Bw As IO.BinaryWriter, Value As String)
        Dim Bytes As Byte() = System.Text.Encoding.UTF8.GetBytes(Value)
        NbtWriteUInt16BE(Bw, Bytes.Length)
        Bw.Write(Bytes)
    End Sub

End Module
