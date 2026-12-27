Imports System.Net
Imports System.Security.Cryptography
Imports System.Text

''' <summary>
''' 更新清单校验：云端放 3 份互相校验的清单，两个更新源各取一遍，多数表决后采用。
''' 每份清单 = 版本号 + 随机串 + 加密数据 + HMAC 签名，改一个字节就校验不过。
''' </summary>
Public Module ModUpdate

    '内嵌主密钥：改动这里之后，云端 3 份清单必须用同一个密钥重新生成
    Private Const MasterSecret As String = "PCLRev-2026-12-UPD-7c41a98e5b2d6f03"

    Friend Const UpdateRepo As String = "1lbh1/PCL-Cloud"
    Private Const ManifestFolder As String = "cloud/"

    '三个更新源：优先走可用加速镜像（直连 GitHub 经常超时），最后尝试直连
    Private ReadOnly Sources As String() = {
        "https://gh-proxy.com/https://raw.githubusercontent.com/" & UpdateRepo & "/main/" & ManifestFolder,
        "https://ghproxy.net/https://raw.githubusercontent.com/" & UpdateRepo & "/main/" & ManifestFolder,
        "https://raw.githubusercontent.com/" & UpdateRepo & "/main/" & ManifestFolder
    }

    Friend Class UpdateInfo
        Public Version As String
        Public Url As String
        Public Sha256 As String
        Public Notes As String
    End Class

#Region "密钥与编解码"

    Private Function Sha256Bytes(Data As Byte()) As Byte()
        Using H As SHA256 = SHA256.Create()
            Return H.ComputeHash(Data)
        End Using
    End Function

    Private Function KeyFor(Id As Integer, Purpose As String) As Byte()
        Return Sha256Bytes(Encoding.UTF8.GetBytes($"{MasterSecret}|{Id}|{Purpose}"))
    End Function

    Private Function HmacHex(Id As Integer, Text As String) As String
        Using H As New HMACSHA256(KeyFor(Id, "sign"))
            Return BitConverter.ToString(H.ComputeHash(Encoding.UTF8.GetBytes(Text))).Replace("-", "").ToLowerInvariant()
        End Using
    End Function

    Private Function AesIv(Id As Integer) As Byte()
        Return Sha256Bytes(Encoding.UTF8.GetBytes($"{MasterSecret}|{Id}|iv")).Take(16).ToArray()
    End Function

    Private Function EncryptPayload(Id As Integer, Plain As String) As String
        Using A As Aes = Aes.Create()
            A.Key = KeyFor(Id, "enc")
            A.IV = AesIv(Id)
            A.Mode = CipherMode.CBC
            A.Padding = PaddingMode.PKCS7
            Using E = A.CreateEncryptor()
                Dim Buf As Byte() = Encoding.UTF8.GetBytes(Plain)
                Return Convert.ToBase64String(E.TransformFinalBlock(Buf, 0, Buf.Length))
            End Using
        End Using
    End Function

    Private Function DecryptPayload(Id As Integer, Base64 As String) As String
        Using A As Aes = Aes.Create()
            A.Key = KeyFor(Id, "enc")
            A.IV = AesIv(Id)
            A.Mode = CipherMode.CBC
            A.Padding = PaddingMode.PKCS7
            Using D = A.CreateDecryptor()
                Dim Buf As Byte() = Convert.FromBase64String(Base64)
                Return Encoding.UTF8.GetString(D.TransformFinalBlock(Buf, 0, Buf.Length))
            End Using
        End Using
    End Function

#End Region

#Region "清单校验"

    ''' <summary>
    ''' 解析并校验一份清单；签名不符或数据解不开一律返回 False。
    ''' </summary>
    Private Function TryParseManifest(Json As String, ByRef Info As UpdateInfo, ByRef Id As Integer) As Boolean
        Info = Nothing
        Id = 0
        Try
            Dim O As JObject = JObject.Parse(Json)
            Id = If(O("id")?.ToObject(Of Integer), 0)
            If Id < 1 OrElse Id > 3 Then Return False
            Dim V As String = If(O("v")?.ToString, "")
            Dim N As String = If(O("n")?.ToString, "")
            Dim D As String = If(O("d")?.ToString, "")
            Dim S As String = If(O("s")?.ToString, "").ToLowerInvariant()
            If V = "" OrElse D = "" OrElse S = "" Then Return False
            If HmacHex(Id, V & "|" & N & "|" & D) <> S Then Return False
            Dim Parts As String() = DecryptPayload(Id, D).Split("|"c)
            If Parts.Length < 3 Then Return False
            If Parts(0) <> V Then Return False
            Info = New UpdateInfo With {
                .Version = V,
                .Url = Parts(1),
                .Sha256 = Parts(2).ToLowerInvariant(),
                .Notes = If(Parts.Length > 3, Parts(3), "")
            }
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 本地自检：用同一套密钥现场造一份清单再解回来，确保本地校验数据本身是好的。
    ''' </summary>
    Private Function SelfTest() As Boolean
        Try
            Const Id As Integer = 1
            Dim V As String = VersionBaseName
            Dim N As String = "selftest"
            Dim B64 As String = EncryptPayload(Id, $"{V}|https://example.com/|{New String("0"c, 64)}|自检")
            Dim Obj As New JObject From {
                {"id", Id}, {"v", V}, {"n", N}, {"d", B64}, {"s", HmacHex(Id, V & "|" & N & "|" & B64)}
            }
            Dim Info As UpdateInfo = Nothing
            Dim GotId As Integer = 0
            Return TryParseManifest(Obj.ToString(), Info, GotId) AndAlso GotId = Id AndAlso Info IsNot Nothing AndAlso Info.Version = V
        Catch ex As Exception
            Logger.Warn(ex, "更新清单本地自检失败")
            Return False
        End Try
    End Function

#End Region

#Region "拉取"

    Private Function TryGetText(Url As String) As String
        Try
            Dim Req As HttpWebRequest = DirectCast(WebRequest.Create(Url), HttpWebRequest)
            Req.UserAgent = $"PCL-Beta/{VersionBaseName}"
            Req.Timeout = 6000
            Req.ReadWriteTimeout = 6000
            Req.Headers.Add("Cache-Control", "no-cache")
            Using Resp As HttpWebResponse = DirectCast(Req.GetResponse(), HttpWebResponse)
                Using Reader As New IO.StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Return Reader.ReadToEnd()
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn(ex, $"更新清单拉取失败：{Url}")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 检查更新。FailReason 非空表示本次检查失败（两个源都没拿到可信清单）。
    ''' 返回 Nothing 且 FailReason 为空表示没有新版本。
    ''' </summary>
    Friend Function CheckForUpdate(ByRef FailReason As String) As UpdateInfo
        FailReason = ""
        If Not SelfTest() Then
            FailReason = "本地校验数据异常，已取消本次检查。"
            Return Nothing
        End If

        For Each Source As String In Sources
            Dim Valid As New List(Of UpdateInfo)
            For Index As Integer = 1 To 3
                Dim Text As String = TryGetText(Source & "update" & Index & ".json")
                If Text Is Nothing Then
                    If Index = 1 Then Exit For '首份清单都拿不到就立刻换下一个源，不再空等
                    Continue For
                End If
                Dim Info As UpdateInfo = Nothing
                Dim Id As Integer = 0
                If TryParseManifest(Text, Info, Id) Then Valid.Add(Info)
            Next
            If Valid.Count < 2 Then Continue For '这份源不可信，换下一个

            '多数表决：三份里至少两份版本号一致才算数
            Dim Groups = Valid.GroupBy(Function(X) X.Version).OrderByDescending(Function(G) G.Count()).ToList()
            Dim Top = Groups(0)
            If Top.Count() < 2 OrElse Valid.Count < 2 Then
                FailReason = "更新清单版本号互相矛盾，已放弃本次检查。"
                Return Nothing
            End If
            Dim Picked As UpdateInfo = Top.First()
            If Top.Any(Function(X) Not String.Equals(X.Url, Picked.Url, StringComparison.OrdinalIgnoreCase) OrElse
                                        Not String.Equals(X.Sha256, Picked.Sha256, StringComparison.OrdinalIgnoreCase)) Then
                FailReason = "更新清单内容不一致，已放弃本次检查。"
                Return Nothing
            End If
            Return Picked
        Next

        FailReason = "扫描更新失败：所有更新源都没有取到有效的清单。"
        Return Nothing
    End Function

#End Region

End Module
