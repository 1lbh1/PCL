Imports System.IO
Imports System.IO.Compression

''' <summary>
''' 本地模组图片的长期缓存。
''' 图片以「模组文件名去掉 .jar 后缀 + .png」存放在 PCL 数据目录的 ModLogoCache 文件夹里，
''' 只要本地还有这个模组就一直复用，不会重新下载；模组文件从本地删掉后才会清理对应图片并更新索引。
''' 散图满 20 张时打包成一个 zip；同一级的 zip 满 4 个时全部解压合并成一个更高一级的 zip（之后同样 4 合 1 逐级合并）。
''' 文件夹里的 index.json 记录每张图片的来源地址、下载时间，以及哪些模组正在使用它。
''' </summary>
Public Module ModLogoCache

    Private ReadOnly RootDir As String = Paths.AppData & "ModLogoCache\"
    Private ReadOnly PacksDir As String = RootDir & "packs\"
    Private ReadOnly IndexPath As String = RootDir & "index.json"
    Private Const IndexVersion As Integer = 1
    Private Const PackImageCount As Integer = 20
    Private Const MergePackCount As Integer = 4
    Private Const RetryIntervalMinutes As Integer = 10

    Private ReadOnly SyncRoot As New Object()
    Private Index As JObject = Nothing
    Private ReadOnly BusyImages As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly NotifyWait As New Dictionary(Of String, List(Of LocalResourceFile))(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly FailedAt As New Dictionary(Of String, Date)(StringComparer.OrdinalIgnoreCase)

#Region "索引读写"

    Private Sub EnsureFolder()
        Directory.CreateDirectory(RootDir)
        Directory.CreateDirectory(PacksDir)
    End Sub

    ''' <summary>读取索引（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Function EnsureIndex() As JObject
        If Index IsNot Nothing Then Return Index
        EnsureFolder()
        Dim Loaded As JObject = Nothing
        Try
            Dim Raw As String = FileUtils.TryReadAsString(IndexPath)
            If Not String.IsNullOrWhiteSpace(Raw) Then Loaded = Raw.DeserializeJson()
        Catch ex As Exception
            Logger.Warn(ex, "读取模组图片缓存索引失败，将重建")
        End Try
        If Loaded Is Nothing OrElse Not Loaded.ContainsKey("version") OrElse Loaded("version").ToObject(Of Integer) <> IndexVersion Then
            Loaded = New JObject
            Loaded("version") = IndexVersion
        End If
        If Loaded("images") Is Nothing OrElse TypeOf Loaded("images") IsNot JObject Then Loaded("images") = New JObject
        If Loaded("archives") Is Nothing OrElse TypeOf Loaded("archives") IsNot JObject Then Loaded("archives") = New JObject
        Index = Loaded
        Return Index
    End Function

    ''' <summary>保存索引（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Sub SaveIndex()
        Try
            EnsureFolder()
            FileUtils.Write(IndexPath, Index.ToString(Newtonsoft.Json.Formatting.Indented))
        Catch ex As Exception
            Logger.Warn(ex, "写入模组图片缓存索引失败")
        End Try
    End Sub

    Private Function ParseTime(Text As String) As Date
        Dim D As Date
        If Not String.IsNullOrEmpty(Text) AndAlso Date.TryParse(Text, D) Then Return D
        Return Date.MinValue
    End Function

    ''' <summary>模组对应的缓存图片文件名：模组文件名去掉 .jar/.zip/.litemod 后缀，再换成 .png。</summary>
    Public Function GetImageName(Entry As LocalResourceFile) As String
        Dim Base As String = PathUtils.GetFileNameWithoutExtension(Entry.EnabledName)
        For Each Invalid As Char In Path.GetInvalidFileNameChars()
            Base = Base.Replace(Invalid, "_"c)
        Next
        If String.IsNullOrWhiteSpace(Base) Then Base = "mod"
        Return Base & ".png"
    End Function

    ''' <summary>把某个模组登记到图片的 mods 列表里（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Function RegisterModRef(Node As JObject, Entry As LocalResourceFile, Url As String) As Boolean
        If Node Is Nothing OrElse Entry Is Nothing Then Return False
        Dim ModPath As String = Entry.EnabledFullName
        Dim Mods = TryCast(Node("mods"), JArray)
        If Mods Is Nothing Then
            Mods = New JArray()
            Node("mods") = Mods
        End If
        Dim Changed As Boolean = False
        Dim Exists As Boolean = False
        For Each T In Mods
            If String.Equals(T.ToString, ModPath, StringComparison.OrdinalIgnoreCase) Then
                Exists = True
                Exit For
            End If
        Next
        If Not Exists Then
            Mods.Add(ModPath)
            Changed = True
        End If
        If (Node("url") Is Nothing OrElse String.IsNullOrEmpty(Node("url").ToString())) AndAlso Not String.IsNullOrEmpty(Url) Then
            Node("url") = Url
            Changed = True
        End If
        If Node("time") Is Nothing Then
            Node("time") = Date.Now.ToString("o")
            Changed = True
        End If
        Return Changed
    End Function

#End Region

#Region "对外接口"

    ''' <summary>
    ''' 本地模组列表加载完成后调用：模组文件已经不存在了的图片会被清理掉并同步索引。
    ''' </summary>
    Public Sub SyncWithLocalMods(Mods As IEnumerable(Of LocalResourceFile))
        Try
            Dim Existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If Mods IsNot Nothing Then
                For Each M As LocalResourceFile In Mods
                    Existing.Add(M.EnabledFullName)
                Next
            End If
            Dim ChangedList As Integer = 0
            SyncLock SyncRoot
                Dim Idx = EnsureIndex()
                Dim Changed As Boolean = False
                For Each Prop As JProperty In CType(Idx("images"), JObject).Properties().ToList
                    Dim Name As String = Prop.Name
                    Dim Node = TryCast(Prop.Value, JObject)
                    If Node Is Nothing Then
                        Prop.Remove()
                        Changed = True
                        Continue For
                    End If
                    Dim ModsArr = TryCast(Node("mods"), JArray)
                    If ModsArr Is Nothing Then
                        ModsArr = New JArray()
                        Node("mods") = ModsArr
                    End If
                    Dim Keep As New JArray
                    For Each T In ModsArr
                        Dim P As String = T.ToString
                        If Existing.Contains(P) OrElse FileUtils.Exists(P) Then Keep.Add(P)
                    Next
                    If Keep.Count <> ModsArr.Count Then
                        Node("mods") = Keep
                        Changed = True
                    End If
                    If Keep.Count = 0 Then
                        RemoveImageRecord(Name, DeleteFile:=True)
                        ChangedList += 1
                        Changed = True
                    End If
                Next
                If Changed Then SaveIndex()
            End SyncLock
            If ChangedList > 0 Then Logger.Info($"模组图片缓存：已清理 {ChangedList} 张模组已被删除的图片")
        Catch ex As Exception
            Logger.Warn(ex, "清理模组图片缓存失败")
        End Try
    End Sub

    ''' <summary>
    ''' 给本地模组列表项显示图标：命中缓存直接用本地图片；没命中就后台下载一次并记入缓存。
    ''' 返回 False 表示既没有缓存也没有可下载的图片地址，调用方应显示默认图标或走原来的网络加载。
    ''' </summary>
    Public Function DisplayLogo(Entry As LocalResourceFile, Img As MyImage) As Boolean
        If Entry Is Nothing Then Return False
        Dim Url As String = If(Entry.Project Is Nothing, "", If(Entry.Project.LogoUrl, ""))
        Dim Name As String = GetImageName(Entry)
        Dim LocalPath As String = Nothing
        Dim Action As String = Nothing
        Dim ZipName As String = Nothing
        SyncLock SyncRoot
            Dim Idx = EnsureIndex()
            Dim Node = TryCast(Idx("images")(Name), JObject)
            Dim LooseFile As String = RootDir & Name
            Dim ArchiveName As String = If(Node IsNot Nothing AndAlso Node("archive") IsNot Nothing, Node("archive").ToString(), "")
            If Node IsNot Nothing AndAlso FileUtils.Exists(LooseFile) Then
                '已有同名图片：直接复用
                If RegisterModRef(Node, Entry, Url) Then SaveIndex()
                LocalPath = LooseFile
            ElseIf Node IsNot Nothing AndAlso ArchiveName <> "" AndAlso FileUtils.Exists(PacksDir & ArchiveName) Then
                '图片已经被压进 zip，先解出来再用
                If RegisterModRef(Node, Entry, Url) Then SaveIndex()
                ZipName = ArchiveName
                AddPendingNotify(Name, Entry)
                If BusyImages.Add(Name) Then Action = "extract"
            Else
                '没有缓存，或者缓存文件丢了：下载一次（模组没有网络图标时尝试从 jar 内提取）
                If Node IsNot Nothing Then RemoveImageRecord(Name, DeleteFile:=False)
                Dim FailKey As String = Name & "|" & Url
                Dim FailTime As Date
                If FailedAt.TryGetValue(FailKey, FailTime) AndAlso Date.Now - FailTime < New TimeSpan(0, RetryIntervalMinutes, 0) Then Return False
                AddPendingNotify(Name, Entry)
                If BusyImages.Add(Name) Then Action = "download"
            End If
        End SyncLock
        If LocalPath IsNot Nothing Then
            Img.Source = LocalPath
            Return True
        End If
        Img.Source = PathImage & "Icons/NoIcon.png"
        If Action = "download" Then
            StartDownload(Name, Url, Entry)
        ElseIf Action = "extract" Then
            StartExtract(Name, ZipName)
        End If
        Return True
    End Function

#End Region

#Region "下载与解包"

    Private Sub AddPendingNotify(Name As String, Entry As LocalResourceFile)
        ' 必须在 SyncLock SyncRoot 内调用
        Dim List As List(Of LocalResourceFile) = Nothing
        If Not NotifyWait.TryGetValue(Name, List) Then
            List = New List(Of LocalResourceFile)
            NotifyWait(Name) = List
        End If
        If Not List.Contains(Entry) Then List.Add(Entry)
    End Sub

    ''' <summary>结束某个图片的忙碌状态，把等待中的模组登记进 mods 列表并返回需要通知刷新的模组（必须在锁内调用）。</summary>
    Private Function FinishPendingLocked(Name As String, Node As JObject, Url As String) As List(Of LocalResourceFile)
        BusyImages.Remove(Name)
        Dim List As List(Of LocalResourceFile) = Nothing
        If NotifyWait.TryGetValue(Name, List) Then
            NotifyWait.Remove(Name)
            If Node IsNot Nothing Then
                For Each E In List
                    RegisterModRef(Node, E, Url)
                Next
            End If
        End If
        Return List
    End Function

    Private Sub NotifyEntries(Entries As List(Of LocalResourceFile))
        If Entries Is Nothing Then Return
        For Each E In Entries
            Try
                E.NotifyUpdate()
            Catch ex As Exception
                Logger.Warn(ex, "通知模组图片更新失败")
            End Try
        Next
    End Sub

    Private Sub StartDownload(Name As String, Url As String, Entry As LocalResourceFile)
        RunInNewThread(
            Sub()
                Dim TmpPath As String = RootDir & Name & ".part"
                Dim Notify As List(Of LocalResourceFile) = Nothing
                Try
                    EnsureFolder()
                    Dim Urls As New List(Of String)
                    If Not String.IsNullOrEmpty(Url) Then Urls.Add(Url)
                    If Not String.IsNullOrEmpty(Url) Then
                        Dim Mirror As String = DlSourceModGet(Url)
                        If Not String.IsNullOrEmpty(Mirror) AndAlso Mirror <> Url Then Urls.Add(Mirror)
                    End If
                    If Urls.Any() Then
                        ResourceFetchEngine.FetchImageToFile(Urls, TmpPath, 1)
                    Else
                        '没有网络图标：尝试从模组 jar 里面找内嵌图标
                        ExtractEmbeddedIcon(Entry, TmpPath)
                    End If
                    If Not FileUtils.Exists(TmpPath) OrElse FileUtils.GetInfo(TmpPath).Length <= 0 Then Throw New Exception("下载到的图片为空")
                    Dim LooseFile As String = RootDir & Name
                    SyncLock SyncRoot
                        EnsureFolder()
                        If FileUtils.Exists(LooseFile) Then FileUtils.Delete(LooseFile)
                        File.Move(TmpPath, LooseFile)
                        Dim Idx = EnsureIndex()
                        Dim Node = TryCast(Idx("images")(Name), JObject)
                        If Node Is Nothing Then
                            Node = New JObject
                            Idx("images")(Name) = Node
                        End If
                        Node("url") = If(String.IsNullOrEmpty(Url), "embedded:jar", Url)
                        Node("time") = Date.Now.ToString("o")
                        Node.Remove("archive")
                        FailedAt.Remove(Name & "|" & Url)
                        Notify = FinishPendingLocked(Name, Node, Url)
                        PackIfNeeded()
                        SaveIndex()
                    End SyncLock
                Catch ex As Exception
                    Logger.Warn(ex, $"下载模组图片失败：{Entry.EnabledName}")
                    Try
                        If FileUtils.Exists(TmpPath) Then FileUtils.Delete(TmpPath)
                    Catch
                    End Try
                    SyncLock SyncRoot
                        FailedAt(Name & "|" & Url) = Date.Now
                        BusyImages.Remove(Name)
                        NotifyWait.Remove(Name)
                    End SyncLock
                End Try
                NotifyEntries(Notify)
            End Sub, "ModLogoCache Download " & Name)
    End Sub

    Private Sub StartExtract(Name As String, ZipName As String)
        RunInNewThread(
            Sub()
                Dim LooseFile As String = RootDir & Name
                Dim Notify As List(Of LocalResourceFile) = Nothing
                Try
                    EnsureFolder()
                    SyncLock SyncRoot
                        Dim EntryMissing As Boolean = False
                        If Not FileUtils.Exists(LooseFile) Then
                            Using Arc = ZipFile.OpenRead(PacksDir & ZipName)
                                Dim E = Arc.GetEntry(Name)
                                If E Is Nothing Then
                                    EntryMissing = True
                                Else
                                    E.ExtractToFile(LooseFile, True)
                                End If
                            End Using
                        End If
                        Dim Idx = EnsureIndex()
                        Dim Node = TryCast(Idx("images")(Name), JObject)
                        If EntryMissing Then
                            RemoveImageRecord(Name, DeleteFile:=False)
                            BusyImages.Remove(Name)
                            NotifyWait.Remove(Name)
                            SaveIndex()
                        Else
                            If Node IsNot Nothing Then
                                Node.Remove("archive")
                                Notify = FinishPendingLocked(Name, Node, Node("url")?.ToString)
                            Else
                                BusyImages.Remove(Name)
                                NotifyWait.Remove(Name)
                            End If
                            RemoveFromArchiveList(ZipName, Name)
                            SaveIndex()
                        End If
                    End SyncLock
                Catch ex As Exception
                    Logger.Warn(ex, $"从缓存包解出模组图片失败：{Name}")
                    SyncLock SyncRoot
                        BusyImages.Remove(Name)
                        NotifyWait.Remove(Name)
                    End SyncLock
                End Try
                NotifyEntries(Notify)
            End Sub, "ModLogoCache Extract " & Name)
    End Sub

    ''' <summary>从模组 jar 里找一张内嵌图标（icon.png / logo.png 之类），没有就什么也不做。</summary>
    Private Sub ExtractEmbeddedIcon(Entry As LocalResourceFile, OutPath As String)
        Dim JarPath As String = Entry.EnabledFullName
        If Not FileUtils.Exists(JarPath) Then Return
        Try
            Using Arc = ZipFile.OpenRead(JarPath)
                Dim Best As ZipArchiveEntry = Nothing
                Dim BestRank As Integer = Integer.MaxValue
                For Each E In Arc.Entries
                    Dim N As String = E.FullName.Replace("\", "/").ToLower
                    Dim Rank As Integer = Integer.MaxValue
                    If N = "icon.png" OrElse N = "logo.png" OrElse N = "assets/icon.png" Then
                        Rank = 0
                    ElseIf N.StartsWith("assets/") AndAlso (N.EndsWith("/icon.png") OrElse N.EndsWith("/logo.png")) Then
                        'assets/<modid>/icon.png 优先于更深层目录
                        Rank = If(N.Count(Function(c) c = "/"c) = 2, 1, 2)
                    ElseIf N = "meta-inf/icon.png" OrElse N = "meta-inf/logo.png" Then
                        Rank = 3
                    End If
                    If Rank < BestRank AndAlso E.Length > 0 AndAlso E.Length <= 1024 * 1024 Then
                        Best = E
                        BestRank = Rank
                        If Rank = 0 Then Exit For
                    End If
                Next
                If Best Is Nothing Then Return
                Best.ExtractToFile(OutPath, True)
            End Using
        Catch ex As Exception
            Logger.Info($"读取模组内嵌图标失败（{Entry.EnabledName}）：{ex.Message}")
        End Try
    End Sub

#End Region

#Region "打包与合并"

    Private Function NewArchiveName(Prefix As String, Level As Integer) As String
        Return $"{Prefix}_L{Level}_{Date.Now:yyyyMMdd_HHmmssfff}_{Guid.NewGuid().ToString("N").Substring(0, 6)}.zip"
    End Function

    ''' <summary>散图打包与压缩包 4 合 1（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Sub PackIfNeeded()
        Dim Idx = EnsureIndex()
        Dim Images = CType(Idx("images"), JObject)
        Dim Archives = CType(Idx("archives"), JObject)

        ' 1) 散图满 20 张：最早的 20 张打包成一个 zip
        Dim LooseList As New List(Of (Name As String, Time As Date))
        For Each Prop As KeyValuePair(Of String, JToken) In Images
            Dim Node = TryCast(Prop.Value, JObject)
            If Node Is Nothing Then Continue For
            If Node("archive") IsNot Nothing AndAlso Not String.IsNullOrEmpty(Node("archive").ToString()) Then Continue For
            If Not FileUtils.Exists(RootDir & Prop.Key) Then Continue For
            LooseList.Add((Prop.Key, ParseTime(Node("time")?.ToString)))
        Next
        If LooseList.Count >= PackImageCount Then
            Dim Take = LooseList.OrderBy(Function(x) x.Time).Take(PackImageCount).Select(Function(x) x.Name).ToList
            CreateArchiveFromLoose("pack", 1, Take)
        End If

        ' 2) 同一级的 zip 满 4 个：全部解压，重新打包成一个更高一级的 zip
        Do
            Dim Merged As Boolean = False
            Dim Levels As New List(Of Integer)
            For Each P As JProperty In Archives.Properties
                Dim A = TryCast(P.Value, JObject)
                If A Is Nothing Then Continue For
                Dim Imgs = TryCast(A("images"), JArray)
                If Imgs Is Nothing OrElse Imgs.Count = 0 Then Continue For
                Dim Lvl As Integer = If(A("level") Is Nothing, 1, A("level").ToObject(Of Integer)())
                If Not Levels.Contains(Lvl) Then Levels.Add(Lvl)
            Next
            For Each Level In Levels.OrderBy(Function(l) l)
                Dim Packs As New List(Of (Name As String, Node As JObject))
                For Each P As JProperty In Archives.Properties
                    Dim A = TryCast(P.Value, JObject)
                    If A Is Nothing Then Continue For
                    Dim Imgs = TryCast(A("images"), JArray)
                    If Imgs Is Nothing OrElse Imgs.Count = 0 Then Continue For
                    Dim Lvl As Integer = If(A("level") Is Nothing, 1, A("level").ToObject(Of Integer)())
                    If Lvl <> Level Then Continue For
                    If Not FileUtils.Exists(PacksDir & P.Name) Then Continue For
                    Packs.Add((P.Name, A))
                Next
                If Packs.Count >= MergePackCount Then
                    Dim Selected = Packs.OrderBy(Function(x) ParseTime(x.Node("time")?.ToString)).Take(MergePackCount).ToList
                    CreateArchiveFromPacks("merge", Level + 1, Selected)
                    Merged = True
                    Exit For
                End If
            Next
            If Not Merged Then Exit Do
        Loop
    End Sub

    Private Sub CreateArchiveFromLoose(Prefix As String, Level As Integer, Names As List(Of String))
        EnsureFolder()
        Dim ZipName As String = NewArchiveName(Prefix, Level)
        Dim ZipPath As String = PacksDir & ZipName
        Dim Packed As New List(Of String)
        Try
            Using Fs As New IO.FileStream(ZipPath, FileMode.CreateNew, FileAccess.Write)
                Using Arc As New ZipArchive(Fs, ZipArchiveMode.Create)
                    For Each N In Names
                        Dim Src As String = RootDir & N
                        If Not FileUtils.Exists(Src) Then Continue For
                        ZipFileExtensions.CreateEntryFromFile(Arc, Src, N, CompressionLevel.Optimal)
                        Packed.Add(N)
                    Next
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "打包模组图片缓存失败")
            Try
                FileUtils.Delete(ZipPath)
            Catch
            End Try
            Return
        End Try
        If Packed.Count = 0 Then
            Try
                FileUtils.Delete(ZipPath)
            Catch
            End Try
            Return
        End If
        Dim Idx = EnsureIndex()
        For Each N In Packed
            Dim Node = TryCast(Idx("images")(N), JObject)
            If Node IsNot Nothing Then Node("archive") = ZipName
            Try
                FileUtils.Delete(RootDir & N)
            Catch
            End Try
        Next
        Dim A As New JObject
        A("level") = Level
        A("time") = Date.Now.ToString("o")
        A("images") = New JArray(Packed)
        Idx("archives")(ZipName) = A
        Logger.Info($"模组图片缓存：已将 {Packed.Count} 张图片打包为 {ZipName}")
        SaveIndex()
    End Sub

    Private Sub CreateArchiveFromPacks(Prefix As String, Level As Integer, Packs As List(Of (Name As String, Node As JObject)))
        EnsureFolder()
        Dim ZipName As String = NewArchiveName(Prefix, Level)
        Dim ZipPath As String = PacksDir & ZipName
        Dim Packed As New List(Of String)
        Try
            Using Fs As New IO.FileStream(ZipPath, FileMode.CreateNew, FileAccess.Write)
                Using OutArc As New ZipArchive(Fs, ZipArchiveMode.Create)
                    For Each Pack In Packs
                        Dim SrcZip As String = PacksDir & Pack.Name
                        If Not FileUtils.Exists(SrcZip) Then Continue For
                        Using InArc = ZipFile.OpenRead(SrcZip)
                            For Each E In InArc.Entries
                                If Packed.Any(Function(p) String.Equals(p, E.FullName, StringComparison.OrdinalIgnoreCase)) Then Continue For
                                Dim NewEntry = OutArc.CreateEntry(E.FullName, CompressionLevel.Optimal)
                                Using InS = E.Open()
                                    Using OutS = NewEntry.Open()
                                        InS.CopyTo(OutS)
                                    End Using
                                End Using
                                Packed.Add(E.FullName)
                            Next
                        End Using
                    Next
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "合并模组图片缓存压缩包失败")
            Try
                FileUtils.Delete(ZipPath)
            Catch
            End Try
            Return
        End Try
        If Packed.Count = 0 Then
            Try
                FileUtils.Delete(ZipPath)
            Catch
            End Try
            Return
        End If
        Dim Idx = EnsureIndex()
        For Each Pack In Packs
            For Each T In Pack.Node("images")
                Dim N As String = T.ToString
                Dim Node = TryCast(Idx("images")(N), JObject)
                If Node IsNot Nothing AndAlso String.Equals(Node("archive")?.ToString, Pack.Name, StringComparison.OrdinalIgnoreCase) Then
                    Node("archive") = ZipName
                End If
            Next
            CType(Idx("archives"), JObject).Remove(Pack.Name)
            Try
                FileUtils.Delete(PacksDir & Pack.Name)
            Catch
            End Try
        Next
        Dim A As New JObject
        A("level") = Level
        A("time") = Date.Now.ToString("o")
        A("images") = New JArray(Packed)
        Idx("archives")(ZipName) = A
        Logger.Info($"模组图片缓存：已将 {Packs.Count} 个压缩包合并为 {ZipName}（共 {Packed.Count} 张图片）")
        SaveIndex()
    End Sub

    ''' <summary>把某张图片从压缩包的记录里去掉；包空了就删包（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Sub RemoveFromArchiveList(ArchiveName As String, Name As String)
        Dim Idx = EnsureIndex()
        Dim PackNode = TryCast(Idx("archives")(ArchiveName), JObject)
        If PackNode Is Nothing Then Return
        Dim Imgs = TryCast(PackNode("images"), JArray)
        If Imgs IsNot Nothing Then
            For Each T In Imgs.ToList
                If String.Equals(T.ToString, Name, StringComparison.OrdinalIgnoreCase) Then Imgs.Remove(T)
            Next
        End If
        If Imgs Is Nothing OrElse Imgs.Count = 0 Then
            CType(Idx("archives"), JObject).Remove(ArchiveName)
            Try
                FileUtils.Delete(PacksDir & ArchiveName)
            Catch
            End Try
        End If
    End Sub

#End Region

#Region "删除"

    ''' <summary>删除一张图片的全部记录（必须在 SyncLock SyncRoot 内调用）。</summary>
    Private Sub RemoveImageRecord(Name As String, DeleteFile As Boolean)
        Dim Idx = EnsureIndex()
        Dim Node = TryCast(Idx("images")(Name), JObject)
        If Node Is Nothing Then Return
        Dim ArchiveName As String = If(Node("archive") Is Nothing, "", Node("archive").ToString())
        If ArchiveName <> "" Then
            If DeleteFile Then
                Try
                    RewriteArchiveWithout(ArchiveName, Name)
                Catch ex As Exception
                    Logger.Warn(ex, $"从缓存包中移除模组图片失败：{Name}")
                End Try
            End If
            RemoveFromArchiveList(ArchiveName, Name)
        ElseIf DeleteFile Then
            Try
                FileUtils.Delete(RootDir & Name)
            Catch
            End Try
        End If
        CType(Idx("images"), JObject).Remove(Name)
    End Sub

    Private Sub RewriteArchiveWithout(ArchiveName As String, SkipName As String)
        Dim ZipPath As String = PacksDir & ArchiveName
        If Not FileUtils.Exists(ZipPath) Then Return
        Dim TmpPath As String = ZipPath & ".tmp"
        Using InArc = ZipFile.OpenRead(ZipPath)
            Using Fs As New IO.FileStream(TmpPath, FileMode.Create, FileAccess.Write)
                Using OutArc As New ZipArchive(Fs, ZipArchiveMode.Create)
                    For Each E In InArc.Entries
                        If String.Equals(E.FullName, SkipName, StringComparison.OrdinalIgnoreCase) Then Continue For
                        Dim NewEntry = OutArc.CreateEntry(E.FullName, CompressionLevel.Optimal)
                        Using InS = E.Open()
                            Using OutS = NewEntry.Open()
                                InS.CopyTo(OutS)
                            End Using
                        End Using
                    Next
                End Using
            End Using
        End Using
        FileUtils.Delete(ZipPath)
        IO.File.Move(TmpPath, ZipPath)
    End Sub

#End Region

End Module