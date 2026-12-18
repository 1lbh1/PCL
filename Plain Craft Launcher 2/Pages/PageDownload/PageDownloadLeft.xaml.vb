Public Class PageDownloadLeft
    Implements IRefreshable

#Region "页面切换"

    ''' <summary>
    ''' 当前页面的编号。
    ''' </summary>
    Public PageID As FormMain.PageSubType = FormMain.PageSubType.DownloadInstall

    ''' <summary>
    ''' 勾选事件改变页面。
    ''' </summary>
    Private Sub PageCheck(sender As FrameworkElement, e As RouteEventArgs) Handles ItemInstall.Check, ItemMod.Check, ItemPack.Check, ItemResourcePack.Check, ItemShader.Check, ItemDataPack.Check
        '尚未初始化控件属性时，sender.Tag 为 Nothing，会导致切换到页面 0
        '若使用 IsLoaded，则会导致模拟点击不被执行（模拟点击切换页面时，控件的 IsLoaded 为 False）
        If sender.Tag IsNot Nothing Then PageChange(Val(sender.Tag))
    End Sub

    Public Function PageGet(Optional ID As FormMain.PageSubType = -1)
        If ID = -1 Then ID = PageID
        Select Case ID
            Case FormMain.PageSubType.DownloadInstall
                If FrmDownloadInstall Is Nothing Then FrmDownloadInstall = New PageDownloadInstall
                Return FrmDownloadInstall
            Case FormMain.PageSubType.DownloadMod
                If FrmDownloadMod Is Nothing Then FrmDownloadMod = New PageDownloadMod
                Return FrmDownloadMod
            Case FormMain.PageSubType.DownloadPack
                If FrmDownloadPack Is Nothing Then FrmDownloadPack = New PageDownloadPack
                Return FrmDownloadPack
            Case FormMain.PageSubType.DownloadResourcePack
                If FrmDownloadResourcePack Is Nothing Then FrmDownloadResourcePack = New PageDownloadResourcePack
                Return FrmDownloadResourcePack
            Case FormMain.PageSubType.DownloadShader
                If FrmDownloadShader Is Nothing Then FrmDownloadShader = New PageDownloadShader
                Return FrmDownloadShader
            Case FormMain.PageSubType.DownloadDataPack
                If FrmDownloadDataPack Is Nothing Then FrmDownloadDataPack = New PageDownloadDataPack
                Return FrmDownloadDataPack
            Case Else
                Throw New Exception("未知的下载子页面种类：" & ID)
        End Select
    End Function

    ''' <summary>
    ''' 切换现有页面。
    ''' </summary>
    Public Sub PageChange(ID As FormMain.PageSubType)
        If PageID = ID Then Return
        AniControlEnabled += 1
        Try
            PageChangeRun(PageGet(ID))
            PageID = ID
        Catch ex As Exception
            Logger.Error(ex, $"切换分页面失败（ID {ID}）")
        Finally
            AniControlEnabled -= 1
        End Try
    End Sub
    Private Shared Sub PageChangeRun(Target As MyPageRight)
        AniStop("FrmMain PageChangeRight") '停止主页面的右页面切换动画，防止它与本动画一起触发多次 PageOnEnter
        If Target.Parent IsNot Nothing Then Target.SetValue(ContentPresenter.ContentProperty, Nothing)
        FrmMain.PageRight = Target
        CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnExit()
        AniStart({
            AaCode(
            Sub()
                CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnForceExit()
                FrmMain.PanMainRight.Child = FrmMain.PageRight
                FrmMain.PageRight.Opacity = 0
            End Sub, 130),
            AaCode(
            Sub()
                '延迟触发页面通用动画，以使得在 Loaded 事件中加载的控件得以处理
                FrmMain.PageRight.Opacity = 1
                FrmMain.PageRight.PageOnEnter()
            End Sub, 30, True)
        }, "PageLeft PageChange")
    End Sub

#End Region

    '强制刷新
    Public Sub Refresh_Click(sender As Object, e As EventArgs) '由边栏按钮匿名调用
        Refresh(Val(sender.Tag))
    End Sub
    Public Sub Refresh() Implements IRefreshable.Refresh
        Refresh(FrmMain.PageCurrentSub)
    End Sub
    Public Sub Refresh(SubType As FormMain.PageSubType)
        ResourceProject.Cache.Clear()
        ResourceVersion.ProjectFilesCache.Clear()
        Select Case SubType
            Case FormMain.PageSubType.DownloadInstall
                DlClientListLoader.Start(IsForceRestart:=True)
                DlOptiFineListLoader.Start(IsForceRestart:=True)
                DlForgeListLoader.Start(IsForceRestart:=True)
                DlNeoForgeListLoader.Start(IsForceRestart:=True)
                DlLiteLoaderListLoader.Start(IsForceRestart:=True)
                DlFabricListLoader.Start(IsForceRestart:=True)
                DlFabricApiLoader.Start(IsForceRestart:=True)
                DlOptiFabricLoader.Start(IsForceRestart:=True)
                ItemInstall.Checked = True
            Case FormMain.PageSubType.DownloadMod
                If FrmDownloadMod IsNot Nothing Then
                    FrmDownloadMod.Content.Storage = New ResourceSearcher.SearchResult
                    FrmDownloadMod.Content.Page = 0
                    FrmDownloadMod.PageLoaderRestart()
                End If
                ItemMod.Checked = True
            Case FormMain.PageSubType.DownloadPack
                If FrmDownloadPack IsNot Nothing Then
                    FrmDownloadPack.Content.Storage = New ResourceSearcher.SearchResult
                    FrmDownloadPack.Content.Page = 0
                    FrmDownloadPack.PageLoaderRestart()
                End If
                ItemPack.Checked = True
            Case FormMain.PageSubType.DownloadResourcePack
                If FrmDownloadResourcePack IsNot Nothing Then
                    FrmDownloadResourcePack.Content.Storage = New ResourceSearcher.SearchResult
                    FrmDownloadResourcePack.Content.Page = 0
                    FrmDownloadResourcePack.PageLoaderRestart()
                End If
                ItemResourcePack.Checked = True
            Case FormMain.PageSubType.DownloadShader
                If FrmDownloadShader IsNot Nothing Then
                    FrmDownloadShader.Content.Storage = New ResourceSearcher.SearchResult
                    FrmDownloadShader.Content.Page = 0
                    FrmDownloadShader.PageLoaderRestart()
                End If
                ItemShader.Checked = True
            Case FormMain.PageSubType.DownloadDataPack
                If FrmDownloadDataPack IsNot Nothing Then
                    FrmDownloadDataPack.Content.Storage = New ResourceSearcher.SearchResult
                    FrmDownloadDataPack.Content.Page = 0
                    FrmDownloadDataPack.PageLoaderRestart()
                End If
                ItemDataPack.Checked = True
        End Select
        Hint("正在刷新……", Log:=False)
    End Sub

    Private Sub ItemInstall_Click(sender As Object, e As MouseButtonEventArgs) Handles ItemInstall.Click
        If Not ItemInstall.Checked Then Return
        FrmDownloadInstall.ExitSelectPage()
    End Sub

#Region "服务器直连"

    ''' <summary>
    ''' 列表项点击的包装（MyListItem 的 Click 是 MouseButtonEventArgs）。
    ''' </summary>
    Private Sub ServerDirect_ItemClick(sender As Object, e As Input.MouseButtonEventArgs)
        ServerDirect_Click(sender, Nothing)
    End Sub

    ''' <summary>
    ''' 点服务器图标：输入地址，先连一下确认在线，再问要不要装一样的版本。
    ''' </summary>
    Private Sub ServerDirect_Click(sender As Object, e As EventArgs)
        Dim Address As String = MyMsgBoxInput("服务器直连",
            "填服务器地址。解析会先确认服务器是否开机，再按它用的版本和加载器装一份对应的。",
            Nothing, Nothing, "例如 play.example.com:25565", "开始解析", "取消")
        If String.IsNullOrWhiteSpace(Address) Then Return
        Address = Address.Trim().Replace(" ", "")
        RunInNewThread(
            Sub()
                Try
                    RunInUi(Sub() Hint("正在连接服务器……"))
                    Dim Info As ServerLinkInfo = ServerLinkPing(Address)
                    RunInUi(Sub() AskServerInstall(Info))
                Catch ex As Exception
                    Logger.Warn(ex, "服务器直连解析失败")
                    RunInUi(Sub() MyMsgBox(ex.Message, "解析失败", IsWarn:=True))
                End Try
            End Sub, "ServerDirectPing")
    End Sub

    ''' <summary>
    ''' 解析成功后的确认框。
    ''' </summary>
    Private Sub AskServerInstall(Info As ServerLinkInfo)
        Dim Tip As String = $"服务器在线：{Info.Address}{vbCrLf}"
        Tip &= $"版本：{Info.VersionName}{vbCrLf}"
        If Info.Loader = "原版" Then
            Tip &= "加载器：未识别（服务端没公开，可能是原版、Fabric 服或插件服）" & vbCrLf
        Else
            Tip &= $"加载器：{Info.Loader}{If(Info.LoaderVersion = "", "", " " & Info.LoaderVersion)}{vbCrLf}"
        End If
        Tip &= $"玩家：{Info.Online}/{Info.MaxPlayers}"
        If Info.OnlineMode = 1 Then
            Tip &= vbCrLf & "正版验证：开启（必须正版账号才能进）"
        ElseIf Info.OnlineMode = 0 Then
            Tip &= vbCrLf & "正版验证：关闭（离线账号也能进）"
        Else
            Tip &= vbCrLf & "正版验证：没探出来（服务器可能没开或拒绝了试连）"
        End If
        If Info.Motd <> "" Then Tip &= vbCrLf & $"MOTD：{Info.Motd}"
        If Info.Mods.Count > 0 Then
            Tip &= vbCrLf & $"服务端公开了 {Info.Mods.Count} 个模组"
        Else
            Tip &= vbCrLf & "模组：服务端没公开清单，无法确认有没有（Fabric 与插件服都不会公开）"
        End If
        Tip &= vbCrLf & vbCrLf & "说明：模组清单只有直连的 Forge / NeoForge 服务端才会公开；原版、Fabric、插件服，以及联机助手这类中转，都只能看到版本，看不到模组。"
        Tip &= vbCrLf & vbCrLf & "是否自动下载并安装与它一致的版本？"
        If MyMsgBox(Tip, "解析完成", "下载并安装", "取消") <> 1 Then Return
        RunInNewThread(Sub() ServerInstallRun(Info), "ServerDirectInstall")
    End Sub

    ''' <summary>
    ''' 按解析结果装版本，装完问要不要写进多人游戏列表。
    ''' </summary>
    Private Sub ServerInstallRun(Info As ServerLinkInfo)
        Try
            RunInUi(Sub() Hint("正在获取版本列表……"))
            Dim Manifest As JObject = JObject.Parse(DirectHttpGet("https://launchermeta.mojang.com/mc/game/version_manifest_v2.json"))
            Dim McVer As String = ""
            For Each Token As JToken In Manifest("versions")
                If Token("id").ToString() = Info.VersionName Then McVer = Token("id").ToString() : Exit For
            Next
            If McVer = "" Then
                For Each Token As JToken In Manifest("versions")
                    If Info.VersionName.Contains(Token("id").ToString()) Then McVer = Token("id").ToString() : Exit For
                Next
            End If
            If McVer = "" Then Throw New Exception($"服务器返回的版本是「{Info.VersionName}」，不像正常的版本号（可能处于休眠或维护状态）。请先把服务器唤醒再解析，或者到下载页手动选版本安装")
            Dim Entry As JObject = Nothing
            For Each Token As JToken In Manifest("versions")
                If Token("id").ToString() = McVer Then Entry = Token : Exit For
            Next
            If Entry Is Nothing Then Throw New Exception($"Mojang 版本列表里找不到 {McVer}")

            Dim Loaders As New Dictionary(Of ModLoaders, String)
            Select Case Info.Loader
                Case "NeoForge"
                    Dim Ver As String = CleanLoaderVersion(Info.LoaderVersion)
                    If Ver = "" Then Ver = LatestNeoForge(McVer)
                    If Ver = "" Then Throw New Exception("服务器用的是 NeoForge，但没读到版本号，请到下载页手动选 NeoForge 安装")
                    Loaders(ModLoaders.NeoForge) = Ver
                Case "Forge"
                    Dim Ver As String = CleanLoaderVersion(Info.LoaderVersion)
                    If Ver = "" Then Ver = LatestForge(McVer)
                    If Ver = "" Then Throw New Exception("服务器用的是 Forge，但没读到版本号，请到下载页手动选 Forge 安装")
                    Loaders(ModLoaders.Forge) = Ver
            End Select

            '版本名：1.21.1-服务器 / 1.21.1-NeoForge，重名往后加序号
            Dim BaseName As String = McVer & "-" & If(Info.Loader = "原版", "服务器", Info.Loader)
            Dim NewName As String = BaseName
            Dim Folder As String = McFolderSelected & "versions\" & NewName & "\"
            Dim Index As Integer = 2
            While IO.File.Exists(Folder & NewName & ".json")
                NewName = BaseName & "-" & Index
                Folder = McFolderSelected & "versions\" & NewName & "\"
                Index += 1
            End While

            Dim Request As New McInstallRequest With {
                .NewInstanceName = NewName,
                .InstanceFolder = Folder,
                .Components = New McComponents(McVer, Loaders, Nothing),
                .MinecraftJson = Entry("url").ToString()
            }
            Dim Started As Boolean = False
            '必须等 UI 线程真正跑完 McInstallStart，才能拿到返回值
            RunInUiWait(
                Sub()
                    Hint($"正在安装 {NewName}……")
                    Started = McInstallStart(Request)
                End Sub)
            If Not Started Then Throw New Exception("无法启动版本安装，请看任务列表里的报错")

            '等版本 json 与 jar 都落地
            For Wait As Integer = 0 To 600
                Threading.Thread.Sleep(3000)
                If IO.File.Exists(Folder & NewName & ".json") AndAlso IO.File.Exists(Folder & NewName & ".jar") Then Exit For
            Next
            If Not IO.File.Exists(Folder & NewName & ".json") Then Throw New Exception("等待安装超时，请到下载页看看进度")

            RunInUi(
                Sub()
                    '装完直接把服务器写进多人游戏列表
                    Try
                        ServerListAdd(Info.Address, Info.Address, Folder)
                        ServerListAdd(Info.Address, Info.Address, McFolderSelected)
                    Catch ex As Exception
                        Logger.Warn(ex, "写入多人游戏列表失败")
                        Hint("写入多人游戏列表失败：" & ex.Message, HintType.Red)
                    End Try
                    '刷新版本列表并尽量选中新版本
                    Try
                        LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun, MaxDepth:=1, ExtraPath:="versions\")
                        McInstanceSelected = New McInstance(Folder).Load()
                    Catch ex As Exception
                        Logger.Warn(ex, "刷新版本列表失败")
                    End Try
                    Hint($"版本 {NewName} 已装好，{Info.Address} 已写进多人游戏列表" &
                         If(Info.Loader = "原版", vbCrLf & "如果进服后提示客户端不兼容，说明服务端其实带加载器，手动补装 Fabric 再进", ""), HintType.Green)
                End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "服务器直连安装失败")
            RunInUi(Sub() MyMsgBox("安装失败：" & ex.Message, "服务器直连", IsWarn:=True))
        End Try
    End Sub

    ''' <summary>
    ''' SLP 里的加载器版本可能是 "1.21.1-21.1.80" 这种带前缀的形式。
    ''' </summary>
    Private Function CleanLoaderVersion(Raw As String) As String
        If Raw Is Nothing Then Return ""
        Dim Text As String = Raw.Trim()
        If Text.Contains("-") AndAlso Text.StartsWithF("1.") Then Text = Text.AfterLast("-")
        Return Text
    End Function

    ''' <summary>
    ''' 读不到加载器版本时，从 NeoForge 的 maven 元数据里找最新一个。
    ''' </summary>
    Private Function LatestNeoForge(McVer As String) As String
        Try
            If McVer = "1.20.1" Then Return ""
            Dim Parts As String() = McVer.TrimStart("1"c, "."c).Split("."c)
            If Parts.Length < 2 Then Return ""
            Dim Prefix As String = Parts(0) & "." & Parts(1) & "."
            Dim O As JObject = JObject.Parse(DirectHttpGet("https://maven.neoforged.net/api/maven/versions/releases/net%2Fneoforged%2Fneoforge"))
            Dim Best As String = ""
            For Each Token As JToken In O("versions")
                Dim Ver As String = Token.ToString()
                If Ver.StartsWithF(Prefix) AndAlso Not Ver.Contains("-") Then
                    If Best = "" OrElse McUtils.CompareVersionGE(Ver, Best) Then Best = Ver
                End If
            Next
            Return Best
        Catch ex As Exception
            Logger.Warn(ex, "获取 NeoForge 最新版本失败")
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 读不到加载器版本时，从 Forge 的 promos 里找最新一个。
    ''' </summary>
    Private Function LatestForge(McVer As String) As String
        Try
            Dim O As JObject = JObject.Parse(DirectHttpGet("https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json"))
            Dim Promos As JToken = O("promos")
            If Promos Is Nothing Then Return ""
            Dim Latest As JToken = Promos(McVer & "-latest")
            If Latest IsNot Nothing Then Return Latest.ToString()
            Dim Recommended As JToken = Promos(McVer & "-recommended")
            If Recommended IsNot Nothing Then Return Recommended.ToString()
            Return ""
        Catch ex As Exception
            Logger.Warn(ex, "获取 Forge 最新版本失败")
            Return ""
        End Try
    End Function

#End Region

    ''' <summary>
    ''' 直连安装用的小工具：拉取文本。
    ''' </summary>
    Private Function DirectHttpGet(Url As String) As String
        Using Wc As New Net.WebClient()
            Wc.Headers.Add("User-Agent", "PCL-Rev")
            Wc.Encoding = System.Text.Encoding.UTF8
            Return Wc.DownloadString(Url)
        End Using
    End Function

End Class