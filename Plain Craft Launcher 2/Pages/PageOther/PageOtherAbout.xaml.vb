Public Class PageOtherAbout

    Private Shadows IsLoaded As Boolean = False
    Private Sub PageOtherAbout_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '重复加载部分
        PanBack.ScrollToHome()

        '非重复加载部分
        If IsLoaded Then Return
        IsLoaded = True

        ItemAboutPcl.Info = ItemAboutPcl.Info.Replace("%VERSION%", VersionDisplay).Replace("%VERSIONCODE%", VersionCode).Replace("%BRANCH%", CInt(BuildType))
        If BuildType = BuildTypes.Debug Then
            BtnDonateDonate.Visibility = Visibility.Collapsed
            BtnDonateOutput.Visibility = Visibility.Visible
        End If

    End Sub

    Public Shared Sub CopyIdentify() Handles BtnDonateCopy.Click
        ClipboardSet(Identify)
    End Sub
    Private Sub BtnDonateCodeInput_Click() Handles BtnDonateInput.Click
        InputPotatoCode(False)
    End Sub
    Private Sub BtnDonateOutput_Click(sender As Object, e As EventArgs) Handles BtnDonateOutput.Click
        GeneratePotatoCode()
    End Sub
    Private Sub BtnAboutUpdate_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnAboutUpdate.Click
        UpdateCheckByButton(BtnAboutUpdate)
    End Sub

    ''' <summary>
    ''' 从旧版 PCL 的 Setup.ini 导入设置。
    ''' </summary>
    Private Sub BtnAboutImportOld_Click() Handles BtnAboutImportOld.Click
        Dim Folder As String = Dialogs.SelectFolder("选择旧版 PCL 所在的文件夹（程序目录或 PCL 数据目录都可以）", False).FirstOrDefault
        If String.IsNullOrEmpty(Folder) Then Return
        Dim IniPath As String = ""
        For Each Candidate As String In {IO.Path.Combine(Folder, "Setup.ini"), IO.Path.Combine(Folder, "PCL\Setup.ini")}
            If IO.File.Exists(Candidate) Then
                IniPath = Candidate
                Exit For
            End If
        Next
        If IniPath = "" Then
            MyMsgBox("所选文件夹中未找到旧版 PCL 的 Setup.ini，请选择旧版 PCL 的程序目录，或它旁边的 PCL 文件夹。", "导入旧版数据", IsWarn:=True)
            Return
        End If
        Dim SuccessCount As Integer = 0, SkipCount As Integer = 0
        Try
            For Each Line As String In IO.File.ReadAllLines(IniPath, Text.Encoding.UTF8)
                Dim T As String = Line.Trim()
                If T = "" OrElse T.StartsWith("["c) OrElse T.StartsWith(";"c) Then Continue For
                Dim Idx As Integer = T.IndexOf("="c)
                If Idx <= 0 Then Continue For
                Dim K As String = T.Substring(0, Idx).Trim()
                Dim V As String = T.Substring(Idx + 1).Trim()
                If K = "" OrElse Not Settings.Entries.ContainsKey(K) Then
                    SkipCount += 1
                    Continue For
                End If
                Try
                    Settings.SetSafe(K, V)
                    SuccessCount += 1
                Catch
                    SkipCount += 1
                End Try
            Next
        Catch ex As Exception
            Logger.Error(ex, "导入旧版 PCL 设置失败")
            MyMsgBox("导入失败：" & ex.Message, "导入旧版数据", IsWarn:=True)
            Return
        End Try
        MyMsgBox($"导入完成。{vbCrLf}成功导入 {SuccessCount} 项，跳过 {SkipCount} 项（加密项或无法识别的项）。{vbCrLf}部分设置需要重启启动器后才会完全生效。", "导入旧版数据")
    End Sub

End Class
