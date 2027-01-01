'由于包含加解密等安全信息，本文件中的部分代码已被删除

Friend Module ModSecret

    '标注PCL（改版）的不同分支，仅用于替换标记
    Public Const VersionBranchMain As String = "OpenSource"
    '在开源版的注册表与常规版的注册表隔离，以防数据冲突
    Public Const RegFolder As String = "PCLDebug"
    '用于微软登录的 ClientId
    Public OAuthClientId As String = If(Environment.GetEnvironmentVariable("PCL_MS_CLIENT_ID"), "")
    'CurseForge API Key
    Public CurseForgeAPIKey As String = If(Environment.GetEnvironmentVariable("PCL_CURSEFORGE_API_KEY"), "")
    '用于匿名数据收集的腾讯云日志服务上报 URL，形如 https://{region}.cls.tencentcs.com/track?topic_id={topic_id}
    Public Const ClsBaseUrl As String = ""

#Region "网络鉴权"

    Public Const HasDeveloperKey As Boolean = True

    Friend Function SecretCdnSign(UrlWithMark As String) As String
        If Not UrlWithMark.EndsWithF("{CDN}") Then Return UrlWithMark
        Return UrlWithMark.Replace("{CDN}", "").Replace(" ", "%20")
    End Function
    ''' <summary>
    ''' 设置 Headers 的 UA、Referer。
    ''' </summary>
    Friend Sub SecretHeadersSign(Url As String, ByRef Req As HttpRequestMessage, Optional SimulateBrowserHeaders As Boolean = False)
        If Not Req.Headers.UserAgent.Any Then
            If Url.Contains("baidupcs.com") OrElse Url.Contains("baidu.com") Then
                Req.Headers.Add("User-Agent", "LogStatistic")  '#4951
            ElseIf SimulateBrowserHeaders Then
                Req.Headers.Add("User-Agent", $"PCL2/{VersionBaseName}.{CInt(BuildType)} Mozilla/5.0 AppleWebKit/537.36 Chrome/63.0.3239.132 Safari/537.36")
            Else
                Req.Headers.Add("User-Agent", $"PCL2/{VersionBaseName}.{CInt(BuildType)}")
            End If
        End If
        If Not SimulateBrowserHeaders Then Req.Headers.Add("Referer", $"http://{VersionCode}.open.pcl2.server/")
        If Url.Contains("api.curseforge.com") OrElse Url.Contains("forgecdn.net") Then Req.Headers.Add("x-api-key", CurseForgeAPIKey)
    End Sub

#End Region

#Region "主题"

    Public Color1 As New MyColor(52, 61, 74)
    Public Color2 As New MyColor(11, 91, 203)
    Public Color3 As New MyColor(19, 112, 243)
    Public Color4 As New MyColor(72, 144, 245)
    Public Color5 As New MyColor(150, 192, 249)
    Public Color6 As New MyColor(213, 230, 253)
    Public Color7 As New MyColor(222, 236, 253)
    Public Color8 As New MyColor(234, 242, 254)
    Public ColorBg0 As New MyColor(150, 192, 249)
    Public ColorBg1 As New MyColor(190, Color7)
    Public ColorGray1 As New MyColor(64, 64, 64)
    Public ColorGray2 As New MyColor(115, 115, 115)
    Public ColorGray3 As New MyColor(140, 140, 140)
    Public ColorGray4 As New MyColor(166, 166, 166)
    Public ColorGray5 As New MyColor(204, 204, 204)
    Public ColorGray6 As New MyColor(235, 235, 235)
    Public ColorGray7 As New MyColor(240, 240, 240)
    Public ColorGray8 As New MyColor(245, 245, 245)
    Public ColorSemiTransparent As New MyColor(1, Color8)

    Public ThemeNow As Integer = -1
    Public ColorHue As Integer = 210, ColorSat As Integer = 85, ColorLightAdjust As Integer = 0, ColorHueTopbarDelta As OneOf(Of Integer, Integer()) = 0
    Public ThemeDontClick As Integer = 0

    Public Sub ThemeRefresh(Optional NewTheme As Integer = -1)
        Try
            If ThemeNow = NewTheme AndAlso NewTheme >= 0 Then Return
            If NewTheme >= 0 Then ThemeNow = NewTheme

            Color1 = New MyColor().FromHSL2(ColorHue, ColorSat * 0.2, 25 + ColorLightAdjust * 0.3)
            Color2 = New MyColor().FromHSL2(ColorHue, ColorSat, 45 + ColorLightAdjust)
            Color3 = New MyColor().FromHSL2(ColorHue, ColorSat, 55 + ColorLightAdjust)
            Color4 = New MyColor().FromHSL2(ColorHue, ColorSat, 65 + ColorLightAdjust)
            Color5 = New MyColor().FromHSL2(ColorHue, ColorSat, 80 + ColorLightAdjust * 0.4)
            Color6 = New MyColor().FromHSL2(ColorHue, ColorSat, 91 + ColorLightAdjust * 0.1)
            Color7 = New MyColor().FromHSL2(ColorHue, ColorSat, 95)
            Color8 = New MyColor().FromHSL2(ColorHue, ColorSat, 97)
            ColorBg0 = Color4 * 0.4 + Color5 * 0.4 + ColorGray4 * 0.2
            ColorBg1 = New MyColor(190, Color7)

            ColorSemiTransparent = New MyColor(1, Color8)
            Application.Current.Resources("ColorBrush1") = New SolidColorBrush(Color1)
            Application.Current.Resources("ColorBrush2") = New SolidColorBrush(Color2)
            Application.Current.Resources("ColorBrush3") = New SolidColorBrush(Color3)
            Application.Current.Resources("ColorBrush4") = New SolidColorBrush(Color4)
            Application.Current.Resources("ColorBrush5") = New SolidColorBrush(Color5)
            Application.Current.Resources("ColorBrush6") = New SolidColorBrush(Color6)
            Application.Current.Resources("ColorBrush7") = New SolidColorBrush(Color7)
            Application.Current.Resources("ColorBrush8") = New SolidColorBrush(Color8)
            Application.Current.Resources("ColorBrushBg0") = New SolidColorBrush(ColorBg0)
            Application.Current.Resources("ColorBrushBg1") = New SolidColorBrush(ColorBg1)
            Application.Current.Resources("ColorObject1") = CType(Color1, Color)
            Application.Current.Resources("ColorObject2") = CType(Color2, Color)
            Application.Current.Resources("ColorObject3") = CType(Color3, Color)
            Application.Current.Resources("ColorObject4") = CType(Color4, Color)
            Application.Current.Resources("ColorObject5") = CType(Color5, Color)
            Application.Current.Resources("ColorObject6") = CType(Color6, Color)
            Application.Current.Resources("ColorObject7") = CType(Color7, Color)
            Application.Current.Resources("ColorObject8") = CType(Color8, Color)
            Application.Current.Resources("ColorObjectBg0") = CType(ColorBg0, Color)
            Application.Current.Resources("ColorObjectBg1") = CType(ColorBg1, Color)
            ThemeRefreshMain()
        Catch ex As Exception
            Logger.Error(ex, "刷新主题颜色失败", LogBehavior.Toast)
        End Try
    End Sub
    Public Sub ThemeRefreshMain()
        RunInUi(
        Sub()
            If Not FrmMain.IsLoaded Then Return
            '顶部条背景
            Dim Brush = New LinearGradientBrush With {.EndPoint = New Point(1, 0), .StartPoint = New Point(0, 0)}
            Dim Deltas = ColorHueTopbarDelta.Switch(Function(d) New Integer() {-d, 0, d}, Function(d) d)
            Brush.GradientStops.Add(New GradientStop With {.Offset = 0, .Color = New MyColor().FromHSL2(ColorHue + Deltas(0), ColorSat, 48 + ColorLightAdjust)})
            Brush.GradientStops.Add(New GradientStop With {.Offset = 0.5, .Color = New MyColor().FromHSL2(ColorHue + Deltas(1), ColorSat, 54 + ColorLightAdjust)})
            Brush.GradientStops.Add(New GradientStop With {.Offset = 1, .Color = New MyColor().FromHSL2(ColorHue + Deltas(2), ColorSat, 48 + ColorLightAdjust)})
            FrmMain.PanTitle.Background = Brush
            FrmMain.PanTitle.Background.Freeze()
            '主页面背景
            If Settings.Get(Of Boolean)("UiBackgroundColorful") Then
                Brush = New LinearGradientBrush With {.EndPoint = New Point(0.1, 1), .StartPoint = New Point(0.9, 0)}
                Brush.GradientStops.Add(New GradientStop With {.Offset = -0.1, .Color = New MyColor().FromHSL2(ColorHue - 15, ColorSat * 0.8, 91)})
                Brush.GradientStops.Add(New GradientStop With {.Offset = 0.4, .Color = New MyColor().FromHSL2(ColorHue, ColorSat * 0.8, 91)})
                Brush.GradientStops.Add(New GradientStop With {.Offset = 1.1, .Color = New MyColor().FromHSL2(ColorHue + 15, ColorSat * 0.8, 91)})
                FrmMain.PanForm.Background = Brush
            Else
                FrmMain.PanForm.Background = New MyColor(245, 245, 245)
            End If
            FrmMain.PanForm.Background.Freeze()
        End Sub)
    End Sub
    Friend Sub ThemeCheckAll(EffectSetup As Boolean)
    End Sub
    Friend Function ThemeCheckOne(Id As Integer) As Boolean
        Return True
    End Function
    Friend Function ThemeUnlock(Id As Integer, Optional ShowDoubleHint As Boolean = True, Optional UnlockHint As String = Nothing) As Boolean
        Return False
    End Function

#End Region

#Region "更新"

    Friend Const UpdateRepo As String = "1lbh1/PCL-Cloud"

    ''' <summary>
    ''' 是否已经开始下载更新包（含下载与替换阶段）。
    ''' 0 表示空闲，1 表示正在更新。用 Interlocked 原子读写，保证多个入口互斥。
    ''' 注意不能依赖 RunInUi 的异步回调来设置锁，否则会误判为“另一个入口正在下载”。
    ''' </summary>
    Friend UpdatingNow As Integer = 0

    ''' <summary>
    ''' 更新过程中把触发更新的按钮临时设为不可用：鼠标变禁止符号、按钮变淡，点了只提示正在更新。
    ''' </summary>
    Private Sub SetUpdateBusy(Element As Windows.FrameworkElement, Busy As Boolean)
        If Element Is Nothing Then Return
        RunInUi(
            Sub()
                If Busy Then
                    Element.Cursor = Windows.Input.Cursors.No
                    Element.Opacity = 0.55
                Else
                    Element.ClearValue(Windows.FrameworkElement.CursorProperty)
                    Element.Opacity = 1
                End If
            End Sub)
    End Sub

    Friend Sub UpdateCheckByButton(Optional Sender As Object = Nothing)
        '只有「正在下载更新包」才拦截；单纯检查更新允许各入口各自执行、连续点击
        If Threading.Volatile.Read(UpdatingNow) <> 0 Then
            Hint("正在下载更新包，请稍候……", HintType.Red)
            Return
        End If
        Dim BusyElement As Windows.FrameworkElement = TryCast(Sender, Windows.FrameworkElement)
        SetUpdateBusy(BusyElement, True)
        Hint("正在检查更新……")
        Dim LockedByMe As Boolean = False
        RunInNewThread(
            Sub()
                Try
                    Dim FailReason As String = ""
                    Dim Info As ModUpdate.UpdateInfo = ModUpdate.CheckForUpdate(FailReason)
                    If FailReason <> "" Then
                        Logger.Warn($"检查更新失败：{FailReason}")
                        MyMsgBox(FailReason, "检查更新", IsWarn:=True)
                        Return
                    End If
                    If Info Is Nothing Then
                        MyMsgBox("检查更新未检测到任何新版本。", "检查更新")
                        Return
                    End If
                    Dim RemoteVer As Version = Nothing
                    Dim LocalVer As Version = Nothing
                    Version.TryParse(Info.Version, RemoteVer)
                    Version.TryParse(VersionBaseName, LocalVer)
                    If RemoteVer Is Nothing OrElse LocalVer Is Nothing OrElse RemoteVer <= LocalVer Then
                        MyMsgBox("检查更新未检测到任何新版本。", "检查更新")
                        Return
                    End If

                    Dim Tip As String = $"发现新版本：{Info.Version}{vbCrLf}当前版本：{VersionDisplay}"
                    If Info.Notes <> "" Then Tip &= vbCrLf & vbCrLf & Info.Notes
                    Tip &= vbCrLf & vbCrLf & "是否立即更新？更新完成后启动器会自动重启。"
                    If MyMsgBox(Tip, "发现新版本", "立即更新", "以后再说") <> 1 Then Return

                    '从这里开始才算真正下载更新包，此时才上全局锁，防止多个入口同时下载
                    If Threading.Interlocked.CompareExchange(UpdatingNow, 1, 0) <> 0 Then
                        MyMsgBox("另一个入口已经在下载更新包了，请稍候。", "检查更新")
                        Return
                    End If
                    LockedByMe = True

                    Hint("正在下载更新……")
                    '更新包放在独立文件夹里，更新流程走完自己删干净；优先用空间大的盘
                    Dim UpdateRoot As String = ""
                    Dim DriveList As String() = {"D:\", "E:\", "F:\", "C:\"}
                    For Each Drive As String In DriveList
                        Try
                            Dim TestPath As String = Drive & "PCLUpdateTemp\"
                            IO.Directory.CreateDirectory(TestPath)
                            IO.File.WriteAllText(TestPath & "writetest.tmp", "1")
                            IO.File.Delete(TestPath & "writetest.tmp")
                            UpdateRoot = TestPath
                            Exit For
                        Catch
                        End Try
                    Next
                    If UpdateRoot = "" Then UpdateRoot = IO.Path.Combine(IO.Path.GetTempPath(), "PCLUpdateTemp\")
                    Dim UpdateFolder As String = IO.Path.Combine(UpdateRoot, "PCLUpdate-" & Date.Now.ToString("MMddHHmmss") & "-" & GetUuid()) & "\"
                    IO.Directory.CreateDirectory(UpdateFolder)
                    Dim PackageName As String = IO.Path.GetFileName(New Uri(Info.Url).LocalPath)
                    If PackageName = "" Then PackageName = "PCLUpdate.exe"
                    PackageName = IO.Path.GetFileNameWithoutExtension(PackageName) & "-" & Date.Now.ToString("MMddHHmmss") & ".exe"
                    Dim PackagePath As String = UpdateFolder & PackageName

                    '下载更新包：与 MC 下载一样走加载器任务，进度显示在右下角的任务管理里
                    Hint("正在下载更新，进度可以在右下角的任务管理中查看")
                    Dim UpdateUrls As String() = {
                        Info.Url,
                        "https://gh-proxy.com/" & Info.Url,
                        "https://ghproxy.net/" & Info.Url
                    }
                    Dim UpdateFiles As New List(Of NetFile) From {
                        New NetFile(UpdateUrls, PackagePath, New FileChecker)
                    }
                    Dim UpdateDownloader As New LoaderDownload("下载 PCL 更新包", UpdateFiles)
                    Dim UpdateLoader As New LoaderCombo(Of String)("PCL 更新", New List(Of LoaderBase) From {UpdateDownloader}) With {
                        .OnStateChanged = AddressOf LoaderStateChangedHintOnly}
                    UpdateLoader.Start()
                    LoaderTaskbarAdd(UpdateLoader)
                    RunInUi(
                        Sub()
                            FrmMain.BtnExtraDownload.ShowRefresh()
                            FrmMain.BtnExtraDownload.Ribble()
                        End Sub)
                    UpdateLoader.WaitForExit()

                    '任务被取消（点了任务卡片右上角的 ×）：删掉下了一半的更新包，绝不运行、不替换
                    If UpdateLoader.State <> LoadState.Finished Then
                        Logger.Info("PCL 更新包下载已取消，不执行更新")
                        Try
                            IO.Directory.Delete(UpdateFolder, True)
                        Catch
                        End Try
                        Return
                    End If

                    '校验哈希，防止下载不完整或被中途替换
                    Dim Actual As String
                    Using Fs As IO.FileStream = IO.File.OpenRead(PackagePath)
                        Using Sha As Security.Cryptography.SHA256 = Security.Cryptography.SHA256.Create()
                            Actual = BitConverter.ToString(Sha.ComputeHash(Fs)).Replace("-", "").ToLowerInvariant()
                        End Using
                    End Using
                    If Info.Sha256 <> "" AndAlso Actual <> Info.Sha256 Then
                        Try
                            IO.Directory.Delete(UpdateFolder, True)
                        Catch
                        End Try
                        MyMsgBox("更新包校验失败，可能是下载不完整或文件被替换，请稍后重试。", "更新失败", IsWarn:=True)
                        Return
                    End If

                    RunInUi(Sub() Hint("更新下载完成，正在重启并替换为新版本……", Log:=False))
                    Dim ExePath As String = Process.GetCurrentProcess().MainModule.FileName
                    Dim ExeFolder As String = IO.Path.GetDirectoryName(ExePath)
                    Dim ExeName As String = IO.Path.GetFileName(ExePath)
                    Dim Pid As Integer = Process.GetCurrentProcess().Id
                    Dim BatPath As String = UpdateFolder & "Update.bat"
                    Dim Bat As New Text.StringBuilder()
                    Bat.AppendLine("@echo off")
                    Bat.AppendLine("chcp 936 >nul")
                    '等旧进程真正退出，再替换文件
                    Bat.AppendLine(":waitold")
                    Bat.AppendLine($"tasklist /fi ""PID eq {Pid}"" 2>nul | find ""{Pid}"" >nul")
                    Bat.AppendLine("if not errorlevel 1 (")
                    Bat.AppendLine("  timeout /t 1 /nobreak >nul")
                    Bat.AppendLine("  goto waitold")
                    Bat.AppendLine(")")
                    '替换（复制失败就重试，防止残留占用）
                    Bat.AppendLine(":retrycopy")
                    Bat.AppendLine($"copy /y ""{PackagePath}"" ""{ExePath}"" >nul 2>nul")
                    Bat.AppendLine("if errorlevel 1 (")
                    Bat.AppendLine("  timeout /t 1 /nobreak >nul")
                    Bat.AppendLine("  goto retrycopy")
                    Bat.AppendLine(")")
                    '启动新版客户端
                    Bat.AppendLine($"start """" ""{IO.Path.Combine(ExeFolder, ExeName)}""")
                    '自己清理临时目录
                    Bat.AppendLine("timeout /t 3 /nobreak >nul")
                    Bat.AppendLine($"rd /s /q ""{UpdateFolder.TrimEnd("\"c)}"" 2>nul")
                    Bat.AppendLine("del ""%~f0"" 2>nul")
                    Bat.AppendLine($"rd /s /q ""{UpdateRoot.TrimEnd("\"c)}"" 2>nul")
                    IO.File.WriteAllText(BatPath, Bat.ToString(), Text.Encoding.Default)
                    Process.Start(New ProcessStartInfo("cmd.exe", "/c """ & BatPath & """") With {
                        .UseShellExecute = False, .CreateNoWindow = True, .WindowStyle = ProcessWindowStyle.Hidden})
                    RunInUi(Sub() FrmMain.Close())
                Catch ex As Exception
                    Logger.Error(ex, "检查更新失败")
                    MyMsgBox("检查更新失败：" & ex.Message, "检查更新", IsWarn:=True)
                Finally
                    If LockedByMe Then Threading.Interlocked.Exchange(UpdatingNow, 0)
                    SetUpdateBusy(BusyElement, False)
                End Try
            End Sub, "UpdateCheck")
    End Sub
    Friend IsUpdateWaitingRestart As Boolean = False
    Public Sub UpdateRestart(TriggerRestartAndByEnd As Boolean)
    End Sub
    Public Sub UpdateReplace(ProcessId As Integer, OldFileName As String, NewFileName As String, TriggerRestart As Boolean)
    End Sub

    Friend Function DownloadLatestPCL(TargetBuildType As BuildTypes, LoaderToSyncProgress As LoaderBase) As String
        '注意：如果要自行实现这个功能，请换用另一个文件路径，以免与官方版本冲突
        Return $"{Paths.AppDataThenName}UpdateBase.{TargetBuildType}.exe"
    End Function

#End Region

#Region "联网配置"

    ''' <summary>
    ''' 联网获取的配置信息。
    ''' 若获取失败或仍在获取中，可能为 Nothing。
    ''' </summary>
    Public ServerConfig As JObject

    Public ServerLoader As New LoaderTask(Of Integer, Integer)("PCL（改版）配置加载", Sub()
                                                                     If ServerConfig IsNot Nothing Then Return
                                                                     Dim Json As String = "{'Link':{'EasyTierVersion':20604,'Downloads':['https://ghfast.top/https://github.com/EasyTier/EasyTier/releases/download/v2.6.4/easytier-windows-x86_64-v2.6.4.zip','https://gh-proxy.com/https://github.com/EasyTier/EasyTier/releases/download/v2.6.4/easytier-windows-x86_64-v2.6.4.zip','https://github.com/EasyTier/EasyTier/releases/download/v2.6.4/easytier-windows-x86_64-v2.6.4.zip'],'Argument':'','RandomPeer':2,'Peers':['tcp://et1.fuis.top:11010','tcp://et-cn-02.kivotos.online:11010','tcp://easytier.weiai.org.cn:11010','tcp://183.230.36.171:11010','tcp://225284.xyz:11010'],'PeersBlackList':[],'DiscoverPeerId':0,'DiscoverPeer':'tcp://et1.fuis.top:11010','MandatoryPeers':[]}}"
                                                                     ServerConfig = JObject.Parse(Json.Replace("'", """"))
                                                                 End Sub, Priority:=ThreadPriority.BelowNormal) With
        {.ReloadTimeout = 1000 * 60 * 60} '超时 1 小时

#End Region

#Region "赞助等级"

    Public ReadOnly Property CurrentRank As DonationRank
        Get
            Return DonationRank.None
        End Get
    End Property

    Public Sub InputPotatoCode(IsUpdating As Boolean)
    End Sub
    Friend Sub GeneratePotatoCode()
    End Sub

    ''' <summary>
    ''' 获取设备识别码。
    ''' </summary>
    Friend Function GetIdentify() As String
        Return "0000-0000-0000-0000"
    End Function

#End Region

End Module

