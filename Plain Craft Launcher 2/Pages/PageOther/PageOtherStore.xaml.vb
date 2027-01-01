Imports System.IO
Imports System.Net
Imports System.Security.Cryptography
Imports System.Text

''' <summary>
''' PCL 资源中心：检查 GitHub 连接、上传模组 / 整合包 / 数据包 / 资源包 / 光影、查看已上传内容。
''' </summary>
Public Class PageOtherStore

    Private Const StoreRepo As String = "1lbh1/PCL-Store"
    Private Const StoreBranch As String = "main"

    Private IsLoaded As Boolean = False
    Private SelectedFile As String = Nothing
    ''' <summary>当前选中的自定义标签（逗号分隔），来自「自定义标签」弹窗。</summary>
    Private CustomTags As String = ""

    ''' <summary>预设标签，点一下就能选，不用手打。</summary>
    Private Shared ReadOnly PresetTags As String() = {"优化", "辅助", "科技", "冒险", "装饰", "生存", "建筑", "工具", "整合", "材质", "光影", "趣味"}
    ''' <summary>本机记录的开发者身份，第一次上传时自动生成，用来区分资源是谁传的。</summary>
    Private Shared AuthorId As String = ""

    Private Sub PageOtherStore_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        If IsLoaded Then Return
        IsLoaded = True
        BuildChips(PanTags, PresetTags)
        LoadAuthor()
        UpdateLoaderOptions()
        CheckConnection()
    End Sub

    ''' <summary>
    ''' 生成一排可点的标签。
    ''' </summary>
    Private Sub BuildChips(Panel As WrapPanel, Presets As String())
        Panel.Children.Clear()
        For Each Item As String In Presets
            Panel.Children.Add(New MyCheckBox With {
                .Text = Item,
                .Margin = New Thickness(0, 2, 16, 2)
            })
        Next
    End Sub

    Private VersionListLoading As Boolean = False
    Private VersionListDone As Boolean = False

    ''' <summary>鼠标移到版本选择区域（还没点）就开始后台获取版本列表；移开也不会清空。</summary>
    Private Sub PanMcVer_MouseEnter(sender As Object, e As MouseEventArgs) Handles PanMcVer.MouseEnter
        LoadVersionList()
    End Sub

    ''' <summary>停在上面并点击：没在加载就立刻开始获取。</summary>
    Private Sub PanMcVer_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles PanMcVer.PreviewMouseLeftButtonDown
        LoadVersionList()
    End Sub

    ''' <summary>
    ''' 拉取官方游戏版本列表，塞进下拉框（和设置里的「默认版本隔离」同一个控件）。
    ''' 用 4 个线程一起拉，最多也是 4 个线程。
    ''' </summary>
    Private Sub LoadVersionList()
        If VersionListLoading OrElse VersionListDone Then Return
        VersionListLoading = True
        LabVerHint.Text = "正在获取游戏版本列表……（4 线程）"
        RunInNewThread(
            Sub()
                Dim Versions As New List(Of String)
                For Each Url As String In {"https://launchermeta.mojang.com/mc/game/version_manifest_v2.json",
                                           "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"}
                    Try
                        Dim Raw As String = ResourceFetchEngine.FetchString(Url, 4, 4)
                        Dim O As JObject = JObject.Parse(Raw)
                        For Each Token As JToken In O("versions")
                            If String.Equals(Token("type")?.ToString, "release", StringComparison.OrdinalIgnoreCase) Then
                                Dim V As String = Token("id")?.ToString
                                If Not String.IsNullOrWhiteSpace(V) AndAlso Not Versions.Contains(V) Then Versions.Add(V)
                            End If
                        Next
                        If Versions.Count > 0 Then Exit For
                    Catch ex As Exception
                        Logger.Warn(ex, $"获取游戏版本列表失败：{Url}")
                    End Try
                Next
                RunInUi(
                    Sub()
                        VersionListLoading = False
                        ComboMcVer.Items.Clear()
                        For Each Version As String In Versions
                            ComboMcVer.Items.Add(New MyComboBoxItem With {.Content = Version})
                        Next
                        If Versions.Count = 0 Then
                            LabVerHint.Text = "没能获取到版本列表，把鼠标移上来或点一下重试"
                        Else
                            VersionListDone = True
                            LabVerHint.Text = $"已读取 {Versions.Count} 个正式版，点开下拉选择"
                            ComboMcVer.SelectedIndex = 0
                        End If
                    End Sub)
            End Sub, "StoreVersionList")
    End Sub

    ''' <summary>
    ''' 按分类调整加载器可选项：模组与整合包必须选加载器，其余没有加载器这回事。
    ''' </summary>
    Private Sub UpdateLoaderOptions()
        Dim Options As String()
        If RadioMod.Checked OrElse RadioPack.Checked Then
            Options = {"Fabric", "Forge", "NeoForge", "Quilt"}
        Else
            Options = {"不需要加载器"}
        End If
        ComboLoader.Items.Clear()
        For Each Text As String In Options
            ComboLoader.Items.Add(New MyComboBoxItem With {.Content = Text})
        Next
        ComboLoader.SelectedIndex = 0
        '支持库只有模组才有，资源包 / 数据包 / 光影 / 整合包（zip 类）都没有
        PanLib.Visibility = If(RadioMod.Checked, Visibility.Visible, Visibility.Collapsed)
    End Sub

    Private Sub RadioCategory_Check(sender As Object, e As RouteEventArgs) Handles RadioMod.Check, RadioPack.Check, RadioData.Check, RadioResource.Check, RadioShader.Check
        If Not IsLoaded Then Return
        UpdateLoaderOptions()
    End Sub

    ''' <summary>
    ''' 中文支持二选一：勾上这个就把另一个取消。
    ''' </summary>
    Private Sub RadioChinese_Check(sender As Object, e As RouteEventArgs)
        If RadioChinese.Checked Then RadioAgree.Checked = False
    End Sub

    Private Sub RadioAgree_Check(sender As Object, e As RouteEventArgs)
        If RadioAgree.Checked Then RadioChinese.Checked = False
    End Sub

    ''' <summary>
    ''' 把字节数换成好读的大小：不到 1 MB 就按 KB 显示，不会再出现 0 MB。
    ''' </summary>
    Private Shared Function FormatSize(Bytes As Long) As String
        If Bytes < 0 Then Bytes = 0
        Dim Value As Double = Bytes
        Dim Units As String() = {"B", "KB", "MB", "GB", "TB"}
        Dim Index As Integer = 0
        Do While Value >= 1024 AndAlso Index < Units.Length - 1
            Value /= 1024
            Index += 1
        Loop
        Return $"{Value.ToString(If(Index = 0, "0", "0.##"))} {Units(Index)}"
    End Function

    ''' <summary>读取本机保存的自定义标签（以前用过的，下次打开弹窗还能接着选）。</summary>
    Private Shared Function LoadSavedCustomTags() As List(Of String)
        Dim Result As New List(Of String)
        Try
            Dim Raw As String = Settings.Get(Of String)("StoreCustomTags")
            If Not String.IsNullOrEmpty(Raw) Then
                For Each Part As String In Raw.Split(New Char() {","c, "，"c, "、"c}, StringSplitOptions.RemoveEmptyEntries)
                    Dim T As String = Part.Trim()
                    If T <> "" AndAlso Not Result.Contains(T) Then Result.Add(T)
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取自定义标签失败")
        End Try
        Return Result
    End Function

    ''' <summary>把自定义标签保存到本机设置，下次上传可以直接复用。</summary>
    Private Shared Sub SaveCustomTags(Tags As IEnumerable(Of String))
        Try
            Dim List As New List(Of String)
            For Each Item As String In Tags
                Dim T As String = Item.Trim()
                If T <> "" AndAlso Not List.Contains(T) Then List.Add(T)
            Next
            Settings.Set("StoreCustomTags", String.Join(",", List))
        Catch ex As Exception
            Logger.Warn(ex, "保存自定义标签失败")
        End Try
    End Sub

    ''' <summary>
    ''' 点「自定义标签」：弹出 PCL 内部弹窗，勾以前用过的标签或输入新的，选完自动记到本机。
    ''' </summary>
    Private Sub BtnCustomTags_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCustomTags.Click
        Dim Result As String = MyMsgBoxTagSelect(String.Join(",", LoadSavedCustomTags()))
        If Result Is Nothing Then Return
        CustomTags = Result
        Dim All As New List(Of String)
        All.AddRange(LoadSavedCustomTags())
        For Each Part As String In Result.Split(New Char() {","c, "，"c, "、"c}, StringSplitOptions.RemoveEmptyEntries)
            Dim T As String = Part.Trim()
            If T <> "" AndAlso Not All.Contains(T) Then All.Add(T)
        Next
        SaveCustomTags(All)
        LabCustomTags.Text = If(CustomTags = "", "未选择自定义标签", "已选自定义标签：" & CustomTags)
    End Sub

    ''' <summary>
    ''' 取出这一排里勾上的标签，再并上手打的自定义项。
    ''' </summary>
    Private Function CollectChips(Panel As WrapPanel, Extra As String) As String
        Dim Result As New List(Of String)
        For Each Child As Object In Panel.Children
            Dim Chip As MyCheckBox = TryCast(Child, MyCheckBox)
            If Chip IsNot Nothing AndAlso Chip.Checked Then Result.Add(Chip.Text.Trim())
        Next
        For Each Part As String In Extra.Split(New Char() {","c, "，"c, "、"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
            Dim T As String = Part.Trim()
            If T <> "" AndAlso Not Result.Contains(T) Then Result.Add(T)
        Next
        Return String.Join(",", Result)
    End Function

    ''' <summary>
    ''' 读取本机的开发者身份；没有就生成一个（相当于自动注册一个开发者号）。
    ''' </summary>
    Private Sub LoadAuthor()
        Try
            Dim FilePath As String = Paths.AppDataThenName & "StoreAuthor.json"
            If File.Exists(FilePath) Then
                Dim O As JObject = JObject.Parse(File.ReadAllText(FilePath))
                TextAuthor.Text = If(O("name")?.ToString, "")
                AuthorId = If(O("id")?.ToString, "")
            End If
            If String.IsNullOrEmpty(AuthorId) Then AuthorId = "dev-" & Guid.NewGuid().ToString("N").Substring(0, 8)
            If String.IsNullOrWhiteSpace(TextAuthor.Text) Then TextAuthor.Text = Environment.UserName
        Catch ex As Exception
            Logger.Warn(ex, "读取开发者身份失败")
            If String.IsNullOrEmpty(AuthorId) Then AuthorId = "dev-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        End Try
    End Sub

    ''' <summary>
    ''' 保存开发者身份，下次上传还用这个。
    ''' </summary>
    Private Sub SaveAuthor(Name As String)
        Try
            Dim FilePath As String = Paths.AppDataThenName & "StoreAuthor.json"
            Dim O As New JObject From {{"name", Name}, {"id", AuthorId}}
            File.WriteAllText(FilePath, O.ToString())
        Catch ex As Exception
            Logger.Warn(ex, "保存开发者身份失败")
        End Try
    End Sub


#Region "令牌与请求"

    ''' <summary>
    ''' 读取本机保存的 GitHub 令牌（DPAPI 十六进制文件）。
    ''' </summary>
    Private Shared Function GetToken() As String
        Try
            Dim FilePath As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".github_token_1lbh1.dat")
            If Not File.Exists(FilePath) Then Return ""
            Dim Hex As String = File.ReadAllText(FilePath).Trim()
            Dim Bytes As Byte() = New Byte(Hex.Length \ 2 - 1) {}
            For i As Integer = 0 To Bytes.Length - 1
                Bytes(i) = Convert.ToByte(Hex.Substring(i * 2, 2), 16)
            Next
            Dim Plain As Byte() = ProtectedData.Unprotect(Bytes, Nothing, DataProtectionScope.CurrentUser)
            Dim Text As String = Encoding.Unicode.GetString(Plain).Trim(ChrW(0))
            Dim Match As RegularExpressions.Match = RegularExpressions.Regex.Match(Text, "github_pat_[A-Za-z0-9_]+")
            If Match.Success Then Return Match.Value
            Return ""
        Catch ex As Exception
            Logger.Warn(ex, "读取 GitHub 令牌失败")
            Return ""
        End Try
    End Function

    Private Shared Function Request(Method As String, Url As String, Body As String) As String
        Dim Token As String = GetToken()
        If Token = "" Then Throw New Exception("没有找到本机保存的 GitHub 令牌，请先登录一次。")
        Dim Req As HttpWebRequest = DirectCast(WebRequest.Create(Url), HttpWebRequest)
        Req.Method = Method
        Req.UserAgent = "PCL-Store"
        Req.Accept = "application/vnd.github+json"
        Req.Headers.Add("Authorization", "Bearer " & Token)
        Req.Timeout = 20000
        Req.ReadWriteTimeout = 120000
        If Body IsNot Nothing Then
            Dim Data As Byte() = Encoding.UTF8.GetBytes(Body)
            Req.ContentType = "application/json"
            Req.ContentLength = Data.Length
            Using Stream As Stream = Req.GetRequestStream()
                Stream.Write(Data, 0, Data.Length)
            End Using
        End If
        Try
            Using Resp As HttpWebResponse = DirectCast(Req.GetResponse(), HttpWebResponse)
                Using Reader As New StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Return Reader.ReadToEnd()
                End Using
            End Using
        Catch ex As WebException
            Dim Resp As HttpWebResponse = TryCast(ex.Response, HttpWebResponse)
            If Resp IsNot Nothing Then
                Using Reader As New StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Dim Detail As String = Reader.ReadToEnd()
                    If Detail.Length > 200 Then Detail = Detail.Substring(0, 200)
                    Throw New Exception($"GitHub 返回 {CInt(Resp.StatusCode)}：{Detail}")
                End Using
            End If
            Throw
        End Try
    End Function

#End Region

#Region "连接与列表"

    Private Sub SetStatus(Text As String, Ok As Boolean)
        RunInUi(Sub()
                    LabStatus.Text = Text
                    LabStatus.Foreground = If(Ok, New MyColor(46, 139, 87), New MyColor(200, 60, 60))
                End Sub)
    End Sub

    Private Sub CheckConnection()
        SetStatus("正在检查 GitHub 连接……", True)
        RunInNewThread(
            Sub()
                Try
                    Dim Resp As String = Request("GET", $"https://api.github.com/repos/{StoreRepo}", Nothing)
                    Dim Obj As JObject = JObject.Parse(Resp)
                    SetStatus($"GitHub 已连接：{Obj("full_name")}（分类目录 {FolderCount()} 个）", True)
                    RefreshList()
                Catch ex As Exception
                    SetStatus("GitHub 连接失败：" & ex.Message & "，请检查网络或令牌权限。", False)
                End Try
            End Sub, "StoreCheck")
    End Sub

    Private Function FolderCount() As Integer
        Return 5
    End Function

    Private Function SelectedFolder() As String
        If RadioPack.Checked Then Return "modpacks"
        If RadioData.Checked Then Return "datapacks"
        If RadioResource.Checked Then Return "resourcepacks"
        If RadioShader.Checked Then Return "shaders"
        Return "mods"
    End Function

    Private Function CategoryName(Folder As String) As String
        Select Case Folder
            Case "modpacks" : Return "整合包"
            Case "datapacks" : Return "数据包"
            Case "resourcepacks" : Return "资源包"
            Case "shaders" : Return "光影"
            Case Else : Return "模组"
        End Select
    End Function

    ''' <summary>
    ''' 列表里的一项资源。
    ''' </summary>
    Private Class StoreItem
        Public Folder As String
        Public FileName As String
        Public FileSize As Long
        Public Display As String
        Public Meta As JObject
    End Class

    Private Sub RefreshList()
        Try
            '刷新/上传后先清空旧列表，明确显示正在加载，避免看起来像卡住或内容凭空消失
            RunInUi(Sub()
                        PanList.Children.Clear()
                        LabListEmpty.Text = "正在加载……"
                        LabListEmpty.Visibility = Visibility.Visible
                    End Sub)
            Dim Items As New List(Of StoreItem)
            For Each Folder As String In {"mods", "modpacks", "datapacks", "resourcepacks", "shaders"}
                Try
                    Dim Resp As String = Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{Folder}?ref={StoreBranch}", Nothing)
                    Dim Arr As JArray = JArray.Parse(Resp)
                    For Each Token As JToken In Arr
                        Dim Name As String = If(Token("name")?.ToString, "")
                        If Name = ".gitkeep" OrElse Name = "" Then Continue For
                        If Name.EndsWithF(".info.json") Then Continue For
                        Dim It As New StoreItem With {
                            .Folder = Folder,
                            .FileName = Name,
                            .FileSize = If(Token("size")?.ToObject(Of Long), 0)
                        }
                        It.Meta = GetMeta(Folder, Name)
                        Dim Author As String = "未知来源"
                        Dim Extra As String = ""
                        If It.Meta IsNot Nothing Then
                            Author = If(It.Meta("author")?.ToString, "")
                            If String.IsNullOrWhiteSpace(Author) Then Author = "未知来源"
                            Extra = $"　·　MC {If(It.Meta("mc")?.ToString, "?")}　·　{If(It.Meta("loader")?.ToString, "?")}"
                            Dim Deps As String = If(It.Meta("deps")?.ToString, "")
                            If Not String.IsNullOrWhiteSpace(Deps) Then Extra &= $"　·　需要 {Deps}"
                        End If
                        It.Display = $"👤 {Author}　·　{Name}　·　{CategoryName(Folder)}　·　{FormatSize(It.FileSize)}{Extra}"
                        Items.Add(It)
                    Next
                Catch ex As Exception
                    Logger.Warn(ex, $"读取资源目录失败：{Folder}")
                End Try
            Next
            RunInUi(Sub()
                        PanList.Children.Clear()
                        If Items.Count = 0 Then
                            LabListEmpty.Text = "未找到你上传的资源"
                            LabListEmpty.Visibility = Visibility.Visible
                        Else
                            LabListEmpty.Visibility = Visibility.Collapsed
                        End If
                        For Each It As StoreItem In Items
                            Dim Row As New Grid
                            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                            Dim Block As New TextBlock With {
                                .Text = It.Display,
                                .FontSize = 12.5,
                                .Margin = New Thickness(0, 6, 8, 6),
                                .TextWrapping = TextWrapping.Wrap,
                                .VerticalAlignment = VerticalAlignment.Center
                            }
                            Grid.SetColumn(Block, 0)
                            Row.Children.Add(Block)
                            '每个资源都有「下载」；有信息文件的再加一个「安装」
                            Dim Btns As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
                            Dim BtnDown As New MyButton With {
                                .Text = "下载",
                                .Padding = New Thickness(13, 3, 13, 3),
                                .VerticalAlignment = VerticalAlignment.Center
                            }
                            AddHandler BtnDown.Click, Sub(sender As Object, args As Object) DownloadItem(It)
                            Btns.Children.Add(BtnDown)
                            If It.Meta IsNot Nothing Then
                                Dim Btn As New MyButton With {
                                    .Text = "安装",
                                    .Padding = New Thickness(13, 3, 13, 3),
                                    .Margin = New Thickness(8, 0, 0, 0),
                                    .VerticalAlignment = VerticalAlignment.Center
                                }
                                AddHandler Btn.Click, Sub(sender As Object, args As Object) InstallItem(It)
                                Btns.Children.Add(Btn)
                            End If
                            Grid.SetColumn(Btns, 1)
                            Row.Children.Add(Btns)
                            PanList.Children.Add(Row)
                        Next
                    End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "刷新资源列表失败")
            RunInUi(Sub()
                        PanList.Children.Clear()
                        LabListEmpty.Text = "加载失败：" & ex.Message
                        LabListEmpty.Visibility = Visibility.Visible
                    End Sub)
        End Try
    End Sub

    ''' <summary>
    ''' 读取某个资源旁边记录的信息文件。
    ''' </summary>
    Private Function GetMeta(Folder As String, FileName As String) As JObject
        Try
            Dim Text As String = Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{Folder}/{FileName}.info.json?ref={StoreBranch}", Nothing)
            Dim O As JObject = JObject.Parse(Text)
            If O("content") Is Nothing Then Return Nothing
            Dim Base64 As String = O("content").ToString.Replace(vbLf, "").Replace(vbCr, "")
            Return JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(Base64)))
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 下载资源到本机的「下载\PCL资源中心」文件夹，所有分类共用这一套下载逻辑。
    ''' </summary>
    Private Sub DownloadItem(It As StoreItem)
        LabLog.Text = $"正在下载 {It.FileName}……"
        RunInNewThread(Sub()
                           Try
                               Dim Dir As String = IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "PCL资源中心")
                               If Not IO.Directory.Exists(Dir) Then IO.Directory.CreateDirectory(Dir)
                               Dim Dest As String = IO.Path.Combine(Dir, It.FileName)
                               Dim Url As String = $"https://raw.githubusercontent.com/{StoreRepo}/{StoreBranch}/{It.Folder}/{Uri.EscapeDataString(It.FileName)}"
                               Using Wc As New Net.WebClient()
                                   Wc.Headers.Add("User-Agent", "PCL-Store")
                                   Wc.DownloadFile(Url, Dest)
                               End Using
                               RunInUi(Sub()
                                           LabLog.Text = $"已下载到：{Dest}"
                                           Hint($"下载完成：{It.FileName}", HintType.Green)
                                       End Sub)
                           Catch ex As Exception
                               Logger.Warn(ex, $"下载资源失败：{It.FileName}")
                               RunInUi(Sub() LabLog.Text = "下载失败：" & ex.Message)
                           End Try
                       End Sub, "StoreDownload")
    End Sub

    ''' <summary>
    ''' 安装资源：本机有对应版本就直接装进去，没有就问要不要自动下载一个。
    ''' </summary>
    Private Sub InstallItem(It As StoreItem)
        Dim McText As String = If(It.Meta Is Nothing, "", If(It.Meta("mc")?.ToString, "")).Trim
        Dim Loader As String = If(It.Meta Is Nothing, "", If(It.Meta("loader")?.ToString, "")).Trim.Replace("（无加载器）", "")
        If McText = "" OrElse Loader = "" Then
            Hint("这个资源没有记录 MC 版本或加载器，没法自动安装", HintType.Red)
            Return
        End If
        Dim McVers As List(Of String) = McText.Split(","c).Select(Function(S) S.Trim).Where(Function(S) S <> "").ToList()
        If McVers.Count = 0 Then Return
        LabLog.Text = $"正在查找本机可用的 {McText}（{Loader}）版本……"
        RunInNewThread(
        Sub()
            Dim Target As McInstance = Nothing
            Try
                '等版本列表真正加载完再比对，否则会误判成"本机没有"
                If McInstanceListLoader.State <> LoadState.Finished Then
                    McInstanceListForceRefresh = True
                    McInstanceListLoader.Start()
                    For Wait As Integer = 0 To 120
                        Threading.Thread.Sleep(500)
                        If McInstanceListLoader.State = LoadState.Finished OrElse McInstanceListLoader.State = LoadState.Failed Then Exit For
                    Next
                End If
                For Each Pair In McInstanceList
                    If Pair.Key = McInstanceCardType.Error Then Continue For
                    For Each Inst As McInstance In Pair.Value
                        Try
                            If Loader <> "原版" AndAlso Not LoaderNameOfState(Inst.State) = Loader Then Continue For
                            If Not Inst.IsLoaded Then Inst.Load()
                            Dim Vanilla As String = Inst.Version.Vanilla.ToString
                            If McVers.Any(Function(V) Vanilla = V OrElse Vanilla.StartsWithF(V & ".") OrElse V.StartsWithF(Vanilla & ".")) Then
                                Target = Inst
                                Exit For
                            End If
                        Catch ex As Exception
                            Continue For
                        End Try
                    Next
                    If Target IsNot Nothing Then Exit For
                Next
            Catch ex As Exception
                Logger.Warn(ex, "查找本机版本失败")
            End Try

            If Target IsNot Nothing Then
                RunInUi(Sub() LabLog.Text = $"找到本机版本 {Target.Name}，正在下载资源……")
                Try
                    Dim Tmp As String = IO.Path.Combine(IO.Path.GetTempPath(), "PCLStore_" & It.FileName)
                    Dim Url As String = $"https://raw.githubusercontent.com/{StoreRepo}/{StoreBranch}/{It.Folder}/{Uri.EscapeDataString(It.FileName)}"
                    Using Wc As New Net.WebClient()
                        Wc.DownloadFile(Url, Tmp)
                    End Using
                    Dim SubFolder As String = If(It.Folder = "resourcepacks", "resourcepacks\", If(It.Folder = "shaders", "shaderpacks\", "mods\"))
                    Dim DestDir As String = Target.PathIndie & SubFolder
                    If Not IO.Directory.Exists(DestDir) Then IO.Directory.CreateDirectory(DestDir)
                    IO.File.Copy(Tmp, IO.Path.Combine(DestDir, It.FileName), True)
                    Dim Extra As String = ""
                    If It.Folder = "mods" AndAlso Loader.IndexOf("Fabric", StringComparison.OrdinalIgnoreCase) >= 0 AndAlso
                       Not IO.Path.GetFileName(It.FileName).StartsWith("fabric-api", StringComparison.OrdinalIgnoreCase) Then
                        RunInUi(Sub() LabLog.Text = $"已放入 {It.FileName}，正在自动下载 Fabric API……")
                        Try
                            Extra = "，已自动装好 Fabric API " & EnsureFabricApi(Target.Version.Vanilla.ToString, DestDir)
                        Catch ex As Exception
                            Logger.Warn(ex, "自动下载 Fabric API 失败")
                            Extra = "，但 Fabric API 自动下载失败：" & ex.Message
                        End Try
                    End If
                    RunInUi(Sub()
                                LabLog.Text = $"已安装到 {Target.Name}：{It.FileName}{Extra}，重启游戏后生效。"
                                Hint("安装完成", HintType.Green)
                            End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "安装资源失败")
                    RunInUi(Sub() LabLog.Text = "安装失败：" & ex.Message)
                End Try
                Return
            End If

            '本机没有对应版本：先问一次，点取消就记住，以后不再弹
            Dim Choice As Integer = 0
            RunInUi(Sub() Choice = AskInstallVersion(McText, McVers(0), Loader))
            If Choice <> 1 Then Return

            If Loader = "Fabric" OrElse Loader = "原版" Then
                RunInUi(Sub() LabLog.Text = $"正在自动下载并安装 {McVers(0)}（{Loader}）……")
                Try
                    AutoInstallWithVersion(It, McVers(0), Loader)
                Catch ex As Exception
                    Logger.Warn(ex, "自动安装版本失败")
                    RunInUi(Sub() LabLog.Text = "自动安装版本失败：" & ex.Message)
                End Try
                Return
            End If

            RunInUi(
            Sub()
                PageDownloadInstall.VersionWaitingSelect = McVers(0)
                FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadInstall)
                Hint($"已切到下载页，请在加载器里选 {Loader}", Log:=False)
            End Sub)
        End Sub, "StoreInstall")
    End Sub

    ''' <summary>
    ''' 询问是否自动下载缺少的版本。返回 1 = 继续，2 = 不做（并记住不再询问）。
    ''' </summary>
    Private Function AskInstallVersion(McText As String, McVer As String, Loader As String) As Integer
        Dim Key As String = McText & "|" & Loader
        Dim Declined As New List(Of String)
        Dim Raw As String = Settings.Get(Of String)("StoreDeclineList")
        If Not String.IsNullOrEmpty(Raw) Then Declined.AddRange(Raw.Split("¨"))
        If Declined.Contains(Key) Then
            Hint($"你之前选了不再自动下载 {McText}（{Loader}），要装的话请到下载页手动安装。", HintType.Red)
            Return 2
        End If
        Dim Ask As String = $"本机没有 {McVer}（{Loader}）的版本。" & vbCrLf & vbCrLf &
                            $"点「自动下载」会立刻开始下载安装 {McVer} 的 {Loader} 版本，装好自动把这个资源放进去。" & vbCrLf &
                            "点「取消」以后不再为这个版本提示。"
        If MyMsgBox(Ask, "缺少对应版本", "自动下载", "取消，以后不再询问") = 1 Then Return 1
        Declined.Add(Key)
        Settings.Set("StoreDeclineList", Declined.Join("¨"c))
        Hint("已记住：以后不再询问这个版本", Log:=False)
        Return 2
    End Function

    Private Shared Function NetGetText(Url As String) As String
        Using Wc As New Net.WebClient()
            Wc.Encoding = Encoding.UTF8
            Wc.Headers.Add("User-Agent", "PCL-Store")
            Return Wc.DownloadString(Url)
        End Using
    End Function

    ''' <summary>
    ''' 全自动：先把对应的 MC 版本装好，再把资源放进这个版本的对应文件夹。
    ''' </summary>
    Private Sub AutoInstallWithVersion(It As StoreItem, McVer As String, Loader As String)
        '1. 取原版版本信息
        Dim Manifest As JObject = JObject.Parse(NetGetText("https://launchermeta.mojang.com/mc/game/version_manifest_v2.json"))
        Dim Entry As JObject = Nothing
        For Each Token As JToken In Manifest("versions")
            If Token("id").ToString = McVer Then
                Entry = Token
                Exit For
            End If
        Next
        If Entry Is Nothing Then Throw New Exception($"Mojang 版本列表里找不到 {McVer}")
        '2. 取加载器版本
        Dim Loaders As New Dictionary(Of ModLoaders, String)
        If Loader = "Fabric" Then
            Dim Fab As JArray = JArray.Parse(NetGetText($"https://meta.fabricmc.net/v2/versions/loader/{McVer}"))
            If Fab.Count = 0 Then Throw New Exception($"Fabric 没有支持 {McVer} 的加载器")
            Loaders(ModLoaders.Fabric) = Fab(0)("loader")("version").ToString
            Logger.Info($"自动安装：Fabric 加载器版本 {Loaders(ModLoaders.Fabric)}")
        End If
        '3. 版本名（重名就往后加序号）
        Dim BaseName As String = McVer & If(Loader = "原版", "", "-" & Loader)
        Dim NewName As String = BaseName
        Dim Folder As String = McFolderSelected & "versions\" & NewName & "\"
        Dim Index As Integer = 2
        While IO.File.Exists(Folder & NewName & ".json")
            NewName = BaseName & "-" & Index
            Folder = McFolderSelected & "versions\" & NewName & "\"
            Index += 1
        End While
        '4. 开始安装
        Dim Request As New McInstallRequest With {
            .NewInstanceName = NewName,
            .InstanceFolder = Folder,
            .Components = New McComponents(McVer, Loaders, Nothing),
            .MinecraftJson = Entry("url").ToString
        }
        RunInUi(Sub() LabLog.Text = $"正在自动安装 {NewName}，装完会自动把资源放进去……")
        Dim Started As Boolean = False
        RunInUi(Sub() Started = McInstallStart(Request))
        If Not Started Then Throw New Exception("无法启动版本安装")
        '5. 等安装完成（最多约 25 分钟）
        For Wait As Integer = 0 To 500
            Threading.Thread.Sleep(3000)
            If IO.File.Exists(Folder & NewName & ".json") Then Exit For
        Next
        If Not IO.File.Exists(Folder & NewName & ".json") Then Throw New Exception("等待安装超时，请到下载页看看进度")
        '6. 把资源放进新版本
        Dim SubFolder As String = If(It.Folder = "resourcepacks", "resourcepacks\", If(It.Folder = "shaders", "shaderpacks\", "mods\"))
        Dim DestDir As String = Folder & SubFolder
        If Not IO.Directory.Exists(DestDir) Then IO.Directory.CreateDirectory(DestDir)
        Dim Tmp As String = IO.Path.Combine(IO.Path.GetTempPath(), "PCLStore_" & It.FileName)
        Using Wc As New Net.WebClient()
            Wc.Headers.Add("User-Agent", "PCL-Store")
            Wc.DownloadFile($"https://raw.githubusercontent.com/{StoreRepo}/{StoreBranch}/{It.Folder}/{Uri.EscapeDataString(It.FileName)}", Tmp)
        End Using
        IO.File.Copy(Tmp, IO.Path.Combine(DestDir, It.FileName), True)
        Dim Extra As String = ""
        If It.Folder = "mods" AndAlso Loader.IndexOf("Fabric", StringComparison.OrdinalIgnoreCase) >= 0 AndAlso
           Not IO.Path.GetFileName(It.FileName).StartsWith("fabric-api", StringComparison.OrdinalIgnoreCase) Then
            RunInUi(Sub() LabLog.Text = $"已放入 {It.FileName}，正在自动下载 Fabric API……")
            Try
                Extra = "，并自动装好了 Fabric API " & EnsureFabricApi(McVer, DestDir)
            Catch ex As Exception
                Logger.Warn(ex, "自动下载 Fabric API 失败")
                Extra = "，但 Fabric API 自动下载失败：" & ex.Message
            End Try
        End If
        RunInUi(Sub()
                    LabLog.Text = $"已自动装好 {NewName}，并把 {It.FileName} 放进去了{Extra}。"
                    Hint("已自动下载版本并安装资源", HintType.Green)
                End Sub)
    End Sub

    ''' <summary>
    ''' 把版本的加载器种类换成上传时填的名字。
    ''' </summary>
    Private Shared Function LoaderNameOfState(State As McInstance.McInstanceState) As String
        Select Case State
            Case McInstance.McInstanceState.Fabric
                Return "Fabric"
            Case McInstance.McInstanceState.Forge
                Return "Forge"
            Case McInstance.McInstanceState.NeoForge
                Return "NeoForge"
            Case McInstance.McInstanceState.LiteLoader
                Return "LiteLoader"
            Case Else
                Return "原版"
        End Select
    End Function

#End Region

#Region "上传"

    Private Sub BtnPickFile_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnPickFile.Click
        Try
            Dim Dlg As New Microsoft.Win32.OpenFileDialog With {
                .Title = "选择要上传的文件",
                .Filter = "压缩包与模组|*.zip;*.jar;*.7z;*.mrpack|所有文件|*.*",
                .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            }
            If Dlg.ShowDialog() = True Then
                SelectedFile = Dlg.FileName
                Dim Info As New FileInfo(SelectedFile)
                LabFile.Text = $"已选择：{Info.Name}（{FormatSize(Info.Length)}）"
            End If
        Catch ex As Exception
            Logger.Error(ex, "选择上传文件失败")
        End Try
    End Sub

    Private Sub BtnUpload_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnUpload.Click
        If SelectedFile Is Nothing OrElse Not File.Exists(SelectedFile) Then
            Hint("请先选择要上传的文件", HintType.Red)
            Return
        End If
        Dim Name As String = TextName.Text.Trim()
        If Name = "" Then
            Hint("先填一下名称", HintType.Red)
            Return
        End If

        '上传者名称会记在本机，作为来源标识
        Dim AuthorName As String = TextAuthor.Text.Trim()
        If AuthorName = "" Then
            Hint("填一下上传者名称，用来区分这个资源是谁传的", HintType.Red)
            TextAuthor.Focus()
            Return
        End If
        SaveAuthor(AuthorName)

        '标签必须至少选一个
        Dim Tags As String = CollectChips(PanTags, CustomTags)
        If Tags = "" Then
            Hint("至少选一个标签，方便别人找到这个作品", HintType.Red)
            Return
        End If

        'MC 版本：只认下拉里真实存在的版本
        Dim Folder As String = SelectedFolder()
        Dim McVer As String = ""
        Dim McItem As MyComboBoxItem = TryCast(ComboMcVer.SelectedItem, MyComboBoxItem)
        If McItem IsNot Nothing Then McVer = McItem.Content.ToString.Trim
        If McVer = "" Then
            Hint("先选一个支持的 MC 版本（下拉里没有就是没获取到列表）", HintType.Red)
            Return
        End If
        Dim Loader As String = ""
        Dim LoaderItem As MyComboBoxItem = TryCast(ComboLoader.SelectedItem, MyComboBoxItem)
        If LoaderItem IsNot Nothing Then Loader = LoaderItem.Content.ToString.Trim
        If Loader.StartsWithF("不需要") Then Loader = "无"
        If (SelectedFolder() = "mods" OrElse SelectedFolder() = "modpacks") AndAlso (Loader = "" OrElse Loader = "无") Then
            Hint("模组和整合包要选一个加载器", HintType.Red)
            Return
        End If
        '支持库：只有模组才有，其它分类（zip 类）一律不记录
        Dim Deps As String = ""
        If Folder = "mods" Then Deps = TextLib.Text.Trim().Replace("，", ",")

        '中文支持二选一，必须选一个；没有汉化的要明确同意由资源中心补充
        If Not RadioChinese.Checked AndAlso Not RadioAgree.Checked Then
            MyMsgBox("请先选一项中文支持情况：" & vbCrLf & vbCrLf &
                     "· 已经支持中文——直接选「已支持中文」。" & vbCrLf &
                     "· 还没汉化——选「暂不支持中文，同意由资源中心补充汉化」，为它提供包含之后所有版本的汉化。",
                     "中文支持", IsWarn:=True)
            Return
        End If

        Dim fileName As String = Path.GetFileName(SelectedFile)
        Dim TargetPath As String = $"{Folder}/{fileName}"
        Dim Content As Byte() = File.ReadAllBytes(SelectedFile)
        Dim MaxSize As Long = 41943040
        If Content.LongLength > MaxSize Then
            Hint("文件超过 40 MB，暂时放不下，先压缩一下再传", HintType.Red)
            Return
        End If

        Dim Desc As String = TextDesc.Text.Trim().Replace(vbCrLf, " ").Replace(vbLf, " ")
        Dim RawDesc As String = TextDesc.Text.Trim()
        LabLog.Text = "正在上传……"
        RunInNewThread(
            Sub()
                Try
                    '同名文件先查一下，拿到 sha 才能覆盖
                    Dim Sha As String = Nothing
                    Try
                        Dim Old As JObject = JObject.Parse(Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{TargetPath}?ref={StoreBranch}", Nothing))
                        Sha = If(Old("sha")?.ToString, Nothing)
                    Catch
                        Sha = Nothing
                    End Try

                    Dim Msg As String = $"上传 {Name}（{CategoryName(Folder)}）" &
                                        If(Tags = "", "", $"，标签：{Tags}") &
                                        $"，MC：{McVer}，加载器：{Loader}" &
                                        If(Desc = "", "", $"，介绍：{Desc}")
                    Dim Body As New JObject From {
                        {"message", Msg},
                        {"content", Convert.ToBase64String(Content)},
                        {"branch", StoreBranch}
                    }
                    If Sha IsNot Nothing Then Body("sha") = Sha
                    Request("PUT", $"https://api.github.com/repos/{StoreRepo}/contents/{TargetPath}", Body.ToString())
                    '同时写一份信息文件，安装时靠它判断要装到哪个 MC 版本上
                    '注意：这段在后台线程里跑，只能用提前取好的 RawDesc，不能碰 UI 控件
                    Dim MetaError As String = Nothing
                    Try
                        Dim MetaPath As String = $"{Folder}/{fileName}.info.json"
                        Dim MetaSha As String = Nothing
                        Try
                            Dim OldMeta As JObject = JObject.Parse(Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{MetaPath}?ref={StoreBranch}", Nothing))
                            MetaSha = If(OldMeta("sha")?.ToString, Nothing)
                        Catch
                            MetaSha = Nothing
                        End Try
                        Dim Meta As New JObject From {
                            {"name", Name},
                            {"desc", RawDesc},
                            {"tags", Tags},
                            {"mc", McVer},
                            {"loader", Loader},
                            {"deps", Deps},
                            {"libs", If(Folder = "mods", Deps, "")},
                            {"author", AuthorName},
                            {"authorId", AuthorId},
                            {"category", Folder},
                            {"file", fileName},
                            {"time", Date.Now.ToString("yyyy-MM-dd HH:mm:ss")}
                        }
                        Dim MetaBody As New JObject From {
                            {"message", $"资源信息：{Name}"},
                            {"content", Convert.ToBase64String(Encoding.UTF8.GetBytes(Meta.ToString()))},
                            {"branch", StoreBranch}
                        }
                        If MetaSha IsNot Nothing Then MetaBody("sha") = MetaSha
                        Request("PUT", $"https://api.github.com/repos/{StoreRepo}/contents/{MetaPath}", MetaBody.ToString())
                    Catch ex As Exception
                        MetaError = ex.Message
                        Logger.Warn(ex, "上传资源信息文件失败")
                    End Try
                    RunInUi(Sub()
                                If MetaError = Nothing Then
                                    LabLog.Text = $"上传成功：{fileName}" & vbCrLf & "已经出现在下方列表里了。"
                                Else
                                    LabLog.Text = $"上传成功：{fileName}" & vbCrLf & $"但资源信息没传上去（{MetaError}），列表里会显示成「未知来源」。"
                                End If
                                Hint("上传完成", HintType.Green)
                            End Sub)
                    RefreshList()
                Catch ex As Exception
                    RunInUi(Sub() LabLog.Text = "上传失败：" & ex.Message)
                    Logger.Error(ex, "上传资源失败")
                End Try
            End Sub, "StoreUpload")
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Hint("正在刷新列表……", Log:=False)
        RunInNewThread(Sub() RefreshList(), "StoreRefresh")
    End Sub

#End Region

#Region "拖拽上传"

    ''' <summary>
    ''' 在资源中心页面拖入文件：按当前选中的分类校验，通过就当作要上传的文件，不会安装到游戏。
    ''' 返回 True 表示这次拖拽已经被处理（无论成功还是提示失败）。
    ''' </summary>
    Public Function HandleDrop(PathList As List(Of String)) As Boolean
        If PathList Is Nothing OrElse PathList.Count = 0 Then Return False
        Dim FilePath As String = PathList(0)
        If PathList.Count > 1 Then
            Hint("一次只能拖入一个文件来上传", HintType.Red)
            Return True
        End If
        If Not File.Exists(FilePath) Then Return False

        Dim Folder As String = SelectedFolder()
        Dim Category As String = CategoryName(Folder)
        Dim Ext As String = PathUtils.GetExtension(FilePath).ToLowerInvariant()

        '模组分类只认模组文件；其它分类只认压缩包
        Dim Accepted As Boolean
        If Folder = "mods" Then
            Accepted = {"jar", "litemod"}.Contains(Ext)
        ElseIf Folder = "modpacks" Then
            Accepted = {"zip", "mrpack", "7z"}.Contains(Ext)
        Else
            Accepted = Ext = "zip"
        End If
        If Not Accepted Then
            Hint("PCL 无法确定适合的操作……", HintType.Red)
            Return True
        End If

        '文件头检查：压缩包 / 模组文件必须是有效格式，否则直接判为上传失败
        If Not CheckFileHeader(FilePath, Ext) Then
            Hint($"上传失败：{Path.GetFileName(FilePath)} 的文件头不对，可能已损坏或并不是{Category}文件", HintType.Red)
            Return True
        End If

        SelectedFile = FilePath
        Dim Info As New FileInfo(FilePath)
        LabFile.Text = $"已选择：{Info.Name}（{FormatSize(Info.Length)}）"
        If TextName.Text.Trim = "" Then TextName.Text = Path.GetFileNameWithoutExtension(FilePath)
        Hint($"已把 {Info.Name} 当作要上传的{Category}，填好信息后点「上传」", HintType.Green)
        Return True
    End Function

    ''' <summary>
    ''' 简单的文件头校验：zip 系（含 jar / mrpack / litemod）看 PK，7z 看 7z 标记。
    ''' </summary>
    Private Function CheckFileHeader(FilePath As String, Ext As String) As Boolean
        Try
            Using Fs As Stream = File.OpenRead(FilePath)
                Dim Head(5) As Byte
                Dim Count As Integer = Fs.Read(Head, 0, 6)
                If Ext = "7z" Then
                    Return Count >= 6 AndAlso Head(0) = &H37 AndAlso Head(1) = &H7A AndAlso Head(2) = &HBC AndAlso Head(3) = &HAF
                Else
                    'PK\x03\x04 普通压缩包，PK\x05\x06 空包，PK\x07\x08 分卷
                    Return Count >= 4 AndAlso Head(0) = &H50 AndAlso Head(1) = &H4B AndAlso
                           ((Head(2) = &H3 AndAlso Head(3) = &H4) OrElse (Head(2) = &H5 AndAlso Head(3) = &H6) OrElse (Head(2) = &H7 AndAlso Head(3) = &H8))
                End If
            End Using
        Catch ex As Exception
            Logger.Warn(ex, $"检查文件头失败：{FilePath}")
            Return False
        End Try
    End Function

#End Region

End Class
