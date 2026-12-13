Public Class PageSetupSystem


    Private Sub PageSetupSystem_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '重复加载部分
        PanBack.ScrollToHome()

        If BuildType = BuildTypes.Release Then
            PanDonate.Visibility = Visibility.Collapsed
        Else
            PanDonate.Visibility = Visibility.Visible
            ItemSystemUpdateDownload.Content = "在有新版本时自动下载（更新快照版前需要先输入土豆码）"
        End If

        '非重复加载部分
        Static IsLoaded As Boolean = False
        If IsLoaded Then Return
        IsLoaded = True

        AniControlEnabled += 1
        Reload()
        SliderLoad()
        ComboHelpLanguage.SelectedIndex = If(Settings.Get(Of Boolean)("ToolHelpChinese"), 0, 1)
        AniControlEnabled -= 1

    End Sub
    Public Sub Reload()
        SettingService.RefreshSettings(Me)
    End Sub
    Public Sub Reset()
        Try
            SettingService.ResetSettings(Me)
            Logger.Info("已初始化启动器页设置")
            Hint("已初始化启动器页设置！", HintType.Green, False)
        Catch ex As Exception
            Logger.Error(ex, "初始化启动器页设置失败", LogBehavior.Alert)
        End Try
        Reload()
    End Sub

    '滑动条
    Private Sub SliderLoad()
        SliderDownloadThread.GetHintText = Function(v) v + 1
        SliderDownloadSpeed.GetHintText =
        Function(v)
            Select Case v
                Case Is <= 14
                    Return (v + 1) * 0.1 & " M/s"
                Case Is <= 31
                    Return (v - 11) * 0.5 & " M/s"
                Case Is <= 41
                    Return (v - 21) & " M/s"
                Case Else
                    Return "无限制"
            End Select
        End Function
        SliderDebugAnim.GetHintText = Function(v) If(v > 29, "关闭", (v / 10 + 0.1) & "x")
    End Sub
    Private Sub SliderDownloadThread_PreviewChange(sender As Object, e As RouteEventArgs) Handles SliderDownloadThread.PreviewChange
        If SliderDownloadThread.Value < 100 Then Return
        If Not Settings.Get(Of Boolean)("HintDownloadThread") Then
            Settings.Set("HintDownloadThread", True)
            MyMsgBox("如果设置过多的下载线程，可能会导致下载时出现非常严重的卡顿。" & vbCrLf &
                     "一般设置 64 线程即可满足大多数下载需求，除非你知道你在干什么，否则不建议设置更多的线程数！", "警告", "我知道了", IsWarn:=True)
        End If
    End Sub

    '识别码/土豆码替代入口
    Private Sub BtnSystemIdentify_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemIdentify.Click
        PageOtherAbout.CopyIdentify()
    End Sub
    Private Sub BtnSystemUnlock_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemUnlock.Click
        InputPotatoCode(False)
    End Sub

    '调试模式
    Private Sub CheckDebugMode_Change() Handles CheckDebugMode.Change
        If AniControlEnabled = 0 Then Hint("部分调试信息将在刷新或启动器重启后切换显示！",, False)
    End Sub

    '自动更新
    Private Sub ComboSystemActivity_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboSystemActivity.SelectionChanged
        If AniControlEnabled <> 0 Then Return
        If ComboSystemActivity.SelectedIndex <> 2 Then Return
        If MyMsgBox("若选择此项，即使在将来出现严重问题时，你也无法获取相关通知。" & vbCrLf &
                    "例如，如果发现某个版本游戏存在严重 Bug，你可能就会因为无法得到通知而导致无法预知的后果。" & vbCrLf & vbCrLf &
                    "一般选择 仅在有重要通知时显示公告 就可以让你尽量不受打扰了。" & vbCrLf &
                    "除非你在制作服务器整合包，或时常手动更新启动器，否则极度不推荐选择此项！", "警告", "我知道我在做什么", "取消", IsWarn:=True) = 2 Then
            If e.RemovedItems.Count > 0 Then ComboSystemActivity.SelectedItem = e.RemovedItems(0)
        End If
    End Sub
    Private Sub ComboSystemUpdate_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboSystemUpdate.SelectionChanged
        If AniControlEnabled <> 0 Then Return
        If ComboSystemUpdate.SelectedIndex <> 3 Then Return
        If MyMsgBox("若选择此项，即使在启动器将来出现严重问题时，你也无法获取更新并获得修复。" & vbCrLf &
                    "例如，如果官方修改了登录方式，从而导致现有启动器无法登录，你可能就会因为无法更新而无法开始游戏。" & vbCrLf & vbCrLf &
                    "一般选择 仅在有重大漏洞更新时显示提示 就可以让你尽量不受打扰了。" & vbCrLf &
                    "除非你在制作服务器整合包，或时常手动更新启动器，否则极度不推荐选择此项！", "警告", "我知道我在做什么", "取消", IsWarn:=True) = 2 Then
            If e.RemovedItems.Count > 0 Then ComboSystemUpdate.SelectedItem = e.RemovedItems(0)
        End If
    End Sub
    Private Sub BtnSystemUpdate_Click(sender As Object, e As EventArgs) Handles BtnSystemUpdate.Click
        UpdateCheckByButton(sender)
    End Sub

    'GitHub 镜像测速
    Private Sub BtnGithubMirrorTest_Click() Handles BtnGithubMirrorTest.Click
        Hint("正在测试各 GitHub 镜像的速度……")
        RunInNewThread(
        Sub()
            Try
                Dim Result As String = TestAllMirrors()
                Hint($"GitHub 镜像测速结果：{vbCrLf}{Result}")
            Catch ex As Exception
                Logger.Error(ex, "测试 GitHub 镜像速度失败")
                Hint("测试镜像速度失败：" & ex.Message, HintType.Red)
            End Try
        End Sub, "Github Mirror Test")
    End Sub
    ''' <summary>
    ''' 启动器是否已经是最新版？
    ''' 若返回 Nothing，则代表无更新缓存文件或出错。
    ''' </summary>
    Public Shared Function IsLauncherNewest() As Boolean?
        Try
            '尝试从配置中获取版本
            Dim TargetVersion = ServerConfig?("Update")?(BuildType.ToString)?("VersionCode")
            If TargetVersion Is Nothing Then Return Nothing
            '确认是否为最新
            Return CInt(TargetVersion) <= VersionCode
        Catch ex As Exception
            Logger.Error(ex, "确认启动器更新失败")
            Return Nothing
        End Try
    End Function

#Region "导出 / 导入设置"

    Private Const SettingsRegPath As String = "Software\PCL"

    '游戏语言
    Private Sub ComboHelpLanguage_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboHelpLanguage.SelectionChanged
        If AniControlEnabled <> 0 Then Return
        Settings.Set("ToolHelpChinese", ComboHelpLanguage.SelectedIndex = 0)
        Hint("游戏语言已设置为 " & If(ComboHelpLanguage.SelectedIndex = 0, "中文", "English"), HintType.Green, False)
    End Sub

    '导出：把 HKCU\Software\PCL 下的全部设置写成文本文件
    Private Sub BtnSystemSettingExp_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemSettingExp.Click
        Try
            Dim Dlg As New Microsoft.Win32.SaveFileDialog With {
                .Title = "导出 PCL（改版）设置",
                .Filter = "PCL 设置文件|*.pclset|所有文件|*.*",
                .FileName = $"PCL设置_{Date.Now:yyyyMMdd}.pclset"
            }
            If Dlg.ShowDialog() <> True Then Return
            Dim Sb As New Text.StringBuilder()
            Using Key As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(SettingsRegPath)
                If Key Is Nothing Then
                    Hint("没有找到可导出的设置。", HintType.Red)
                    Return
                End If
                Dim Count As Integer = 0
                Sb.AppendLine("[PCL]")
                Sb.AppendLine("Version=" & VersionBaseName)
                Sb.AppendLine("Time=" & Date.Now.ToString("yyyy-MM-dd HH:mm:ss"))
                For Each Name As String In Key.GetValueNames()
                    If String.IsNullOrEmpty(Name) Then Continue For
                    Dim Kind As Microsoft.Win32.RegistryValueKind = Key.GetValueKind(Name)
                    Dim Val As Object = Key.GetValue(Name)
                    Dim Text As String
                    Select Case Kind
                        Case Microsoft.Win32.RegistryValueKind.Binary
                            Text = "bin:" & Convert.ToBase64String(CType(Val, Byte()))
                        Case Microsoft.Win32.RegistryValueKind.MultiString
                            Text = "multi:" & String.Join(vbTab, CType(Val, String()))
                        Case Microsoft.Win32.RegistryValueKind.DWord, Microsoft.Win32.RegistryValueKind.QWord
                            Text = "num:" & Val.ToString()
                        Case Else
                            Text = "str:" & If(Val Is Nothing, "", Val.ToString())
                    End Select
                    Sb.AppendLine(Name.Replace("=", "==") & "=" & Text.Replace(vbCr, "").Replace(vbLf, "\n"))
                    Count += 1
                Next
                IO.File.WriteAllText(Dlg.FileName, Sb.ToString(), Text.Encoding.UTF8)
                Hint($"已导出 {Count} 项设置！", HintType.Green)
                Logger.Info($"已导出 {Count} 项设置到 {Dlg.FileName}")
            End Using
        Catch ex As Exception
            Logger.Error(ex, "导出设置失败")
            Hint("导出设置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    '导入：读回导出的文件并写回注册表
    Private Sub BtnSystemSettingImp_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSystemSettingImp.Click
        Try
            Dim Dlg As New Microsoft.Win32.OpenFileDialog With {
                .Title = "选择要导入的 PCL（改版）设置文件",
                .Filter = "PCL 设置文件|*.pclset|所有文件|*.*"
            }
            If Dlg.ShowDialog() <> True Then Return
            Dim Pairs As New List(Of KeyValuePair(Of String, String))
            For Each Line As String In IO.File.ReadAllLines(Dlg.FileName, Text.Encoding.UTF8)
                Dim L As String = Line.Trim()
                If L = "" OrElse L.StartsWith("[") OrElse L.StartsWith(";") Then Continue For
                Dim Idx As Integer = L.IndexOf("="c)
                If Idx <= 0 Then Continue For
                Dim K As String = L.Substring(0, Idx).Replace("==", "=")
                Dim V As String = L.Substring(Idx + 1)
                If K = "Version" OrElse K = "Time" Then Continue For
                Pairs.Add(New KeyValuePair(Of String, String)(K, V))
            Next
            If Pairs.Count = 0 Then
                Hint("这个文件里没有可导入的设置。", HintType.Red)
                Return
            End If
            If MyMsgBox($"即将导入 {Pairs.Count} 项设置，同名的当前设置会被覆盖。{vbCrLf}导入后建议重启启动器让全部设置生效。{vbCrLf}{vbCrLf}确定继续吗？", "导入设置", "继续导入", "取消") <> 1 Then Return
            Using Key As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(SettingsRegPath)
                For Each Item In Pairs
                    Dim V As String = Item.Value
                    If V.StartsWith("bin:") Then
                        Key.SetValue(Item.Key, Convert.FromBase64String(V.Substring(4)), Microsoft.Win32.RegistryValueKind.Binary)
                    ElseIf V.StartsWith("multi:") Then
                        Key.SetValue(Item.Key, V.Substring(6).Split(CChar(vbTab)), Microsoft.Win32.RegistryValueKind.MultiString)
                    ElseIf V.StartsWith("num:") Then
                        Dim Num As Long
                        Long.TryParse(V.Substring(4), Num)
                        If Num >= Integer.MinValue AndAlso Num <= Integer.MaxValue Then
                            Key.SetValue(Item.Key, CInt(Num), Microsoft.Win32.RegistryValueKind.DWord)
                        Else
                            Key.SetValue(Item.Key, Num, Microsoft.Win32.RegistryValueKind.QWord)
                        End If
                    Else
                        Dim Raw As String = If(V.StartsWith("str:"), V.Substring(4), V).Replace("\n", vbLf)
                        Key.SetValue(Item.Key, Raw, Microsoft.Win32.RegistryValueKind.String)
                    End If
                Next
            End Using
            Hint($"已导入 {Pairs.Count} 项设置，重启启动器后全部生效！", HintType.Green)
            Logger.Info($"已从 {Dlg.FileName} 导入 {Pairs.Count} 项设置")
            Reload()
            ComboHelpLanguage.SelectedIndex = If(Settings.Get(Of Boolean)("ToolHelpChinese"), 0, 1)
        Catch ex As Exception
            Logger.Error(ex, "导入设置失败")
            Hint("导入设置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

#End Region

End Class
