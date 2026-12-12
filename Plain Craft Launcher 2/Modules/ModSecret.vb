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

    Friend Sub UpdateCheckByButton()
        Hint("正在检查更新……")
        RunInNewThread(
            Sub()
                Try
                    Dim Raw As String
                    Using Wc As New Net.WebClient()
                        Wc.Headers.Add("User-Agent", $"PCL-Beta/{VersionBaseName}")
                        Wc.Headers.Add("Accept", "application/vnd.github+json")
                        Raw = Wc.DownloadString($"https://api.github.com/repos/{UpdateRepo}/releases/latest")
                    End Using
                    Dim Obj As JObject = JObject.Parse(Raw)
                    Dim Tag As String = If(Obj("tag_name")?.ToString, "").Trim().TrimStart("v"c, "V"c)
                    Dim PageUrl As String = If(Obj("html_url")?.ToString, "")
                    If Tag = "" Then Throw New Exception("远端未返回版本号")
                    Dim LocalVer As Version = Nothing
                    Version.TryParse(VersionBaseName, LocalVer)
                    Dim RemoteVer As Version = Nothing
                    Version.TryParse(Tag, RemoteVer)
                    If RemoteVer IsNot Nothing AndAlso LocalVer IsNot Nothing AndAlso RemoteVer > LocalVer Then
                        Dim Target As String = If(PageUrl = "", $"https://github.com/{UpdateRepo}/releases", PageUrl)
                        '挑选更新包：优先 zip，其次 exe
                        Dim DownUrl As String = "", AssetName As String = ""
                        Dim Assets As JArray = TryCast(Obj("assets"), JArray)
                        If Assets IsNot Nothing Then
                            For Each A In Assets
                                Dim Name As String = If(A("name")?.ToString, "")
                                Dim Url As String = If(A("browser_download_url")?.ToString, "")
                                If Url = "" Then Continue For
                                If Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
                                    DownUrl = Url : AssetName = Name
                                    Exit For
                                End If
                                If DownUrl = "" AndAlso Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then
                                    DownUrl = Url : AssetName = Name
                                End If
                            Next
                        End If
                        If DownUrl = "" Then
                            MyMsgBox($"发现新版本：{Tag}{vbCrLf}该版本没有提供可自动更新的文件。{vbCrLf}是否打开下载页面手动更新？", "发现新版本", "打开页面", "以后再说",
                                     Button1Action:=Sub() OpenWebsite(Target))
                            Return
                        End If
                        If MyMsgBox($"发现新版本：{Tag}{vbCrLf}当前版本：{VersionDisplay}{vbCrLf}是否立即更新？更新完成后启动器会自动重启。", "发现新版本", "立即更新", "以后再说") <> 1 Then Return
                        '下载并准备替换
                        Hint("正在下载更新……")
                        Dim UpdateFolder As String = Paths.AppDataThenName & "Update\"
                        If Not IO.Directory.Exists(UpdateFolder) Then IO.Directory.CreateDirectory(UpdateFolder)
                        Dim PackagePath As String = UpdateFolder & AssetName
                        Using Wc As New Net.WebClient()
                            Wc.Headers.Add("User-Agent", $"PCL-Beta/{VersionBaseName}")
                            Wc.DownloadFile(DownUrl, PackagePath)
                        End Using
                        Dim ExecFolder As String = IO.Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName)
                        Dim NewFolder As String = UpdateFolder & "New\"
                        If IO.Directory.Exists(NewFolder) Then IO.Directory.Delete(NewFolder, True)
                        IO.Directory.CreateDirectory(NewFolder)
                        If AssetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
                            FileUtils.ExtractToDirectory(PackagePath, NewFolder)
                            '压缩包可能套了一层目录，若只有唯一子目录且无文件则下钻一层
                            If IO.Directory.GetFiles(NewFolder).Length = 0 Then
                                Dim SubDirs As String() = IO.Directory.GetDirectories(NewFolder)
                                If SubDirs.Length = 1 Then
                                    For Each F In IO.Directory.GetFiles(SubDirs(0), "*", IO.SearchOption.AllDirectories)
                                        Dim Rel As String = F.Substring(SubDirs(0).Length).TrimStart("\"c)
                                        Dim Dest As String = IO.Path.Combine(NewFolder, Rel)
                                        Dim DestDir As String = IO.Path.GetDirectoryName(Dest)
                                        If Not IO.Directory.Exists(DestDir) Then IO.Directory.CreateDirectory(DestDir)
                                        IO.File.Copy(F, Dest, True)
                                    Next
                                End If
                            End If
                        Else
                            IO.File.Copy(PackagePath, NewFolder & AssetName, True)
                        End If
                        '写替换脚本
                        Dim ExeName As String = IO.Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName)
                        Dim BatPath As String = UpdateFolder & "Update.bat"
                        Dim Bat As New Text.StringBuilder()
                        Bat.AppendLine("@echo off")
                        Bat.AppendLine("chcp 936 >nul")
                        Bat.AppendLine("timeout /t 3 /nobreak >nul")
                        Bat.AppendLine($"robocopy ""{NewFolder}"" ""{ExecFolder}"" /E /XF *.pdb /R:3 /W:1 >nul")
                        Bat.AppendLine($"start """" ""{IO.Path.Combine(ExecFolder, ExeName)}""")
                        Bat.AppendLine("del ""%~f0""")
                        IO.File.WriteAllText(BatPath, Bat.ToString(), Text.Encoding.Default)
                        Hint("更新已下载完成，启动器即将重启并应用更新")
                        Process.Start(New ProcessStartInfo("cmd.exe", "/c """ & BatPath & """") With {
                            .UseShellExecute = False, .CreateNoWindow = True, .WindowStyle = ProcessWindowStyle.Hidden})
                        RunInUi(Sub() FrmMain.Close())
                    Else
                        MyMsgBox("检查更新未检测到任何新版本。", "检查更新")
                    End If
                Catch ex As Net.WebException
                    Dim Resp As Net.HttpWebResponse = TryCast(ex.Response, Net.HttpWebResponse)
                    If Resp IsNot Nothing AndAlso Resp.StatusCode = Net.HttpStatusCode.NotFound Then
                        MyMsgBox("检查更新未检测到任何新版本。", "检查更新")
                    Else
                        Logger.Error(ex, "检查更新失败")
                        MyMsgBox("检查更新失败，请检查网络连接后重试。", "检查更新", IsWarn:=True)
                    End If
                Catch ex As Exception
                    Logger.Error(ex, "检查更新失败")
                    MyMsgBox("检查更新失败，请检查网络连接后重试。", "检查更新", IsWarn:=True)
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

