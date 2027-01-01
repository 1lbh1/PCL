Imports System.IO
Imports System.Net
Imports System.Security.Cryptography
Imports System.Text

''' <summary>
''' PCL 资源中心（GitHub 仓库 1lbh1/PCL-Store）的读取与转换为社区资源对象的工具。
''' 让资源下载页的「来源」筛选可以选择 GitHub，直接搜索并安装资源中心里上传的资源。
''' </summary>
Public Module ModGitHubStore

    Public Const StoreRepo As String = "1lbh1/PCL-Store"
    Public Const StoreBranch As String = "main"

    Public Class StoreItem
        Public Folder As String
        Public FileName As String
        Public FileSize As Long
        Public RawUrl As String
        Public Meta As JObject
        Public Project As ResourceProject
        Public Version As ResourceVersion
    End Class

    Private ReadOnly SyncRoot As New Object()
    Private CachedItems As List(Of StoreItem) = Nothing
    Private CachedAt As Date = Date.MinValue

    ''' <summary>读取本机保存的 GitHub 令牌（DPAPI 十六进制文件）；没有则留空，匿名访问公开仓库。</summary>
    Private Function GetToken() As String
        Try
            Dim FilePath As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".github_token_1lbh1.dat")
            If Not File.Exists(FilePath) Then Return ""
            Dim Hex As String = File.ReadAllText(FilePath).Trim()
            If Hex.Length < 2 Then Return ""
            Dim Bytes As Byte() = New Byte(Hex.Length \ 2 - 1) {}
            For i As Integer = 0 To Bytes.Length - 1
                Bytes(i) = Convert.ToByte(Hex.Substring(i * 2, 2), 16)
            Next
            Dim Plain As Byte() = ProtectedData.Unprotect(Bytes, Nothing, DataProtectionScope.CurrentUser)
            Dim Text As String = Encoding.Unicode.GetString(Plain).Trim(ChrW(0))
            Dim Match As RegularExpressions.Match = RegularExpressions.Regex.Match(Text, "github_pat_[A-Za-z0-9_]+")
            If Match.Success Then Return Match.Value
            Return ""
        Catch
            Return ""
        End Try
    End Function

    Private Function HttpGet(Url As String, Optional UseAuth As Boolean = True) As String
        Dim Req As HttpWebRequest = DirectCast(WebRequest.Create(Url), HttpWebRequest)
        Req.Method = "GET"
        Req.UserAgent = "PCL-ResourceCenter"
        Req.Accept = If(UseAuth, "application/vnd.github+json", "*/*")
        Req.Timeout = 10000
        Req.ReadWriteTimeout = 15000
        If UseAuth Then
            Dim Token As String = GetToken()
            If Token <> "" Then Req.Headers.Add("Authorization", "Bearer " & Token)
        End If
        Try
            Using Resp As HttpWebResponse = DirectCast(Req.GetResponse(), HttpWebResponse)
                Using Reader As New StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Return Reader.ReadToEnd()
                End Using
            End Using
        Catch ex As WebException
            Dim Resp = TryCast(ex.Response, HttpWebResponse)
            If UseAuth AndAlso Resp IsNot Nothing AndAlso
               (Resp.StatusCode = HttpStatusCode.Unauthorized OrElse Resp.StatusCode = HttpStatusCode.Forbidden) Then
                Return HttpGet(Url, False)
            End If
            Throw
        End Try
    End Function

    Private Function FolderToType(Folder As String) As ResourceTypes
        Select Case Folder
            Case "mods" : Return ResourceTypes.Mod
            Case "modpacks" : Return ResourceTypes.ModPack
            Case "datapacks" : Return ResourceTypes.DataPack
            Case "resourcepacks" : Return ResourceTypes.ResourcePack
            Case "shaders" : Return ResourceTypes.Shader
            Case Else : Return ResourceTypes.Mod
        End Select
    End Function

    Private Function ParseGameVersions(Raw As String) As List(Of String)
        Dim Result As New List(Of String)
        If String.IsNullOrWhiteSpace(Raw) Then Return Result
        For Each Part As String In Raw.Replace("，", ",").Split(","c)
            Dim V As String = Part.Trim()
            If V = "" OrElse V = "全版本" OrElse V = "全部版本" OrElse V = "不需要" OrElse V = "未知" Then Continue For
            If McVersion.IsStandardFormat(V) AndAlso Not Result.Contains(V) Then Result.Add(V)
        Next
        Return Result
    End Function

    Private Function ParseLoaders(Folder As String, Raw As String) As ModLoaders
        If Folder <> "mods" AndAlso Folder <> "modpacks" Then Return ModLoaders.None
        Dim Text As String = If(Raw, "").ToUpperInvariant
        If Text.Contains("NEOFORGE") Then Return ModLoaders.NeoForge
        If Text.Contains("FORGE") Then Return ModLoaders.Forge
        If Text.Contains("FABRIC") OrElse Text.Contains("QUILT") Then Return ModLoaders.Fabric
        Return ModLoaders.None
    End Function

    Private Function BuildItem(Folder As String, FileName As String, FileSize As Long, Meta As JObject) As StoreItem
        Dim RawUrl As String = $"https://raw.githubusercontent.com/{StoreRepo}/{StoreBranch}/{Folder}/{Uri.EscapeDataString(FileName)}"
        Dim Item As New StoreItem With {
            .Folder = Folder,
            .FileName = FileName,
            .FileSize = FileSize,
            .Meta = Meta,
            .RawUrl = RawUrl
        }
        Dim Name As String = If(Meta?("name")?.ToString, "").Trim()
        If Name = "" Then Name = Path.GetFileNameWithoutExtension(FileName)
        Dim Desc As String = If(Meta?("desc")?.ToString, "").Trim()
        Dim TagList As New List(Of String)
        For Each Tag As String In If(Meta?("tags")?.ToString, "").Replace("，", ",").Split(","c)
            Dim T As String = Tag.Trim()
            If T <> "" AndAlso Not TagList.Contains(T) Then TagList.Add(T)
        Next
        If Not TagList.Contains("GitHub") Then TagList.Add("GitHub")
        Dim Type As ResourceTypes = FolderToType(Folder)
        Dim GameVersions As List(Of String) = ParseGameVersions(If(Meta?("mc")?.ToString, ""))
        Dim Drops As New List(Of Integer)
        For Each V In GameVersions
            Try
                Dim Drop As Integer = McVersion.VersionToDrop(V)
                If Drop <> 209 AndAlso Not Drops.Contains(Drop) Then Drops.Add(Drop)
            Catch
            End Try
        Next
        Drops.Sort()
        Drops.Reverse()
        Dim Loaders As ModLoaders = ParseLoaders(Folder, If(Meta?("loader")?.ToString, ""))
        Dim LastUpdate As Date = Date.Now
        Dim TimeText As String = If(Meta?("time")?.ToString, "")
        If TimeText <> "" Then
            Dim Parsed As Date
            If Date.TryParse(TimeText, Parsed) Then LastUpdate = Parsed
        End If
        Dim Id As String = $"github:{Folder}/{FileName}"
        Dim Fake As New JObject
        Fake("Platform") = CInt(ResourcePlatforms.GitHub)
        Fake("Types") = CInt(Type)
        Fake("Slug") = Path.GetFileNameWithoutExtension(FileName)
        Fake("Id") = Id
        Fake("RawName") = Name
        Fake("Description") = Desc
        Fake("Website") = $"https://github.com/{StoreRepo}/blob/{StoreBranch}/{Folder}/{Uri.EscapeDataString(FileName)}"
        Fake("LastUpdate") = LastUpdate
        Fake("DownloadCount") = 0
        If Loaders <> ModLoaders.None Then Fake("ModLoaders") = CInt(Loaders)
        Fake("Tags") = New JArray(TagList)
        If Drops.Any Then Fake("Drops") = New JArray(Drops)
        Dim Project As New ResourceProject(Fake)
        Item.Project = Project
        Dim Ver As New ResourceVersion With {
            .Id = Id & ":file",
            .ResourceType = Type,
            .Display = Name,
            .ReleaseDate = LastUpdate,
            .DownloadCount = 0,
            .Version = Nothing,
            .ModLoaders = Loaders,
            .ReleaseType = ResourceVersion.ReleaseTypes.Release,
            .FileName = FileName,
            .DownloadUrls = New List(Of String) From {"https://gh-proxy.com/" & RawUrl, "https://ghproxy.net/" & RawUrl, RawUrl},
            .Size = If(FileSize > Integer.MaxValue, Integer.MaxValue, CInt(FileSize)),
            .Hash = Nothing
        }
        Dim EffectiveVersions As List(Of String) = If(GameVersions.Any, GameVersions, New List(Of String) From {"未知版本"})
        Ver.GameVersions = New List(Of String)(EffectiveVersions)
        Ver.FileGameVersions = New List(Of String)(EffectiveVersions)
        Item.Version = Ver
        Return Item
    End Function

    ''' <summary>获取资源中心里的全部资源，默认缓存 30 秒。</summary>
    Public Function FetchItems(Optional ForceRefresh As Boolean = False) As List(Of StoreItem)
        SyncLock SyncRoot
            If Not ForceRefresh AndAlso CachedItems IsNot Nothing AndAlso (Date.Now - CachedAt).TotalSeconds < 30 Then Return CachedItems
            Dim Items As New List(Of StoreItem)
            For Each Folder As String In {"mods", "modpacks", "datapacks", "resourcepacks", "shaders"}
                Try
                    Dim RawList As String = HttpGet($"https://api.github.com/repos/{StoreRepo}/contents/{Folder}?ref={StoreBranch}")
                    Dim Arr As JArray = JArray.Parse(RawList)
                    For Each Token As JToken In Arr
                        If Token("type")?.ToString <> "file" Then Continue For
                        Dim Name As String = If(Token("name")?.ToString, "")
                        If Name = "" OrElse Name = ".gitkeep" OrElse Name.EndsWith(".info.json", StringComparison.OrdinalIgnoreCase) Then Continue For
                        Dim Size As Long = If(Token("size")?.ToObject(Of Long), 0)
                        Dim Meta As JObject = Nothing
                        Try
                            '优先走 GitHub API 获取信息文件（国内直连 raw 可能超时），失败再按 raw/镜像顺序重试
                            Dim ApiUrl As String = $"https://api.github.com/repos/{StoreRepo}/contents/{Folder}/{Uri.EscapeDataString(Name)}.info.json?ref={StoreBranch}"
                            Dim ApiText As String = HttpGet(ApiUrl)
                            Dim ApiObj As JObject = JObject.Parse(ApiText)
                            If ApiObj("content") IsNot Nothing Then
                                Dim B64 As String = ApiObj("content").ToString.Replace(vbLf, "").Replace(vbCr, "")
                                Meta = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(B64)))
                            End If
                        Catch ex As Exception
                            Logger.Warn(ex, $"读取 GitHub 资源信息失败：{Folder}/{Name}")
                        End Try
                        If Meta Is Nothing Then
                            Dim RawMeta As String = $"https://raw.githubusercontent.com/{StoreRepo}/{StoreBranch}/{Folder}/{Uri.EscapeDataString(Name)}.info.json"
                            For Each MetaUrl As String In {"https://gh-proxy.com/" & RawMeta, "https://ghproxy.net/" & RawMeta, RawMeta}
                                Try
                                    Meta = JObject.Parse(HttpGet(MetaUrl, False))
                                    Exit For
                                Catch
                                End Try
                            Next
                        End If
                        If Meta Is Nothing Then Meta = New JObject From {{"name", Path.GetFileNameWithoutExtension(Name)}}
                        Items.Add(BuildItem(Folder, Name, Size, Meta))
                    Next
                Catch ex As Exception
                    Logger.Warn(ex, $"读取 GitHub 资源目录失败：{Folder}")
                End Try
            Next
            CachedItems = Items
            CachedAt = Date.Now
            Return Items
        End SyncLock
    End Function

    ''' <summary>按资源下载页的搜索请求筛选 GitHub 资源。</summary>
    Public Function SearchProjects(Request As ResourceSearcher.SearchRequest) As List(Of ResourceProject)
        Dim Result As New List(Of ResourceProject)
        Dim AllItems As List(Of StoreItem) = FetchItems()
        Dim Keyword As String = If(Request.SearchText, "").Trim.ToLowerInvariant()
        For Each Item In AllItems
            Dim Proj = Item.Project
            If Request.Type <> ResourceTypes.Any AndAlso Not Proj.Types.HasFlagF(Request.Type) Then Continue For
            If Keyword <> "" Then
                Dim Haystack As String = ($"{Proj.RawName} {Proj.Description} {Item.FileName} {Proj.Tags.Join(" ")}").ToLowerInvariant()
                Dim Match As Boolean = Haystack.Contains(Keyword)
                If Not Match Then
                    For Each Word In Keyword.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
                        If Haystack.Contains(Word) Then Match = True : Exit For
                    Next
                End If
                If Not Match Then Continue For
            End If
            If Request.GameVersions.Any Then
                Dim ItemVersions = Item.Version.FileGameVersions.Where(Function(v) v <> "未知版本").ToList
                If ItemVersions.Any AndAlso Not ItemVersions.Intersect(Request.GameVersions, StringComparer.OrdinalIgnoreCase).Any Then Continue For
            End If
            If Request.ModLoaders <> ModLoaders.None AndAlso Proj.ModLoaders <> ModLoaders.None AndAlso
               (Proj.ModLoaders And Request.ModLoaders) = ModLoaders.None Then Continue For
            Result.Add(Proj)
        Next
        Logger.Info($"从 GitHub 资源中心搜索到了 {Result.Count} 个工程")
        Return Result
    End Function

    Public Function GetProject(ProjectId As String) As ResourceProject
        For Each Item In FetchItems()
            If Item.Project.Id = ProjectId Then Return Item.Project
        Next
        '缓存过期时强制刷新一次，兼容刚上传的资源
        For Each Item In FetchItems(True)
            If Item.Project.Id = ProjectId Then Return Item.Project
        Next
        Throw New Exception($"GitHub 资源中心里找不到资源：{ProjectId}")
    End Function

    Public Function GetVersions(ProjectId As String) As List(Of ResourceVersion)
        For Each Item In FetchItems()
            If Item.Project.Id = ProjectId Then Return New List(Of ResourceVersion) From {Item.Version}
        Next
        For Each Item In FetchItems(True)
            If Item.Project.Id = ProjectId Then Return New List(Of ResourceVersion) From {Item.Version}
        Next
        Throw New Exception($"GitHub 资源中心里找不到资源：{ProjectId}")
    End Function

End Module
