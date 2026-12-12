Public Class PageDatumConvert

    Private Shadows IsLoaded As Boolean = False

    Private Sub PageDatumConvert_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        If IsLoaded Then Return
        IsLoaded = True
    End Sub

#Region "拖放与选择"

    Private Sub PanDrop_DragEnter(sender As Object, e As DragEventArgs) Handles PanDrop.DragEnter
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effects = DragDropEffects.Copy
        Else
            e.Effects = DragDropEffects.None
        End If
        e.Handled = True
    End Sub

    Private Sub PanDrop_DragOver(sender As Object, e As DragEventArgs) Handles PanDrop.DragOver
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effects = DragDropEffects.Copy
        Else
            e.Effects = DragDropEffects.None
        End If
        e.Handled = True
    End Sub

    Private Sub PanDrop_Drop(sender As Object, e As DragEventArgs) Handles PanDrop.Drop
        Try
            Dim Files As String() = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
            If Files Is Nothing OrElse Files.Length = 0 Then Return
            RunConvert(FindIniCandidates(Files(0)))
        Catch ex As Exception
            Logger.Error(ex, "数据转换器拖放处理失败")
            Hint("转换失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub BtnPickFile_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnPickFile.Click
        Try
            Dim Dlg As New Microsoft.Win32.OpenFileDialog With {
                .Title = "选择旧版 PCL 的程序或配置文件",
                .Filter = "PCL 程序或配置|*.exe;Setup.ini|所有文件|*.*"
            }
            If Dlg.ShowDialog() = True Then RunConvert(FindIniCandidates(Dlg.FileName))
        Catch ex As Exception
            Logger.Error(ex, "数据转换器选择文件失败")
        End Try
    End Sub

    Private Sub BtnPickFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnPickFolder.Click
        Try
            Dim Folder As String = Dialogs.SelectFolder("选择旧版 PCL 所在的文件夹（程序目录或 PCL 数据目录）", False).FirstOrDefault
            If String.IsNullOrEmpty(Folder) Then Return
            RunConvert(FindIniCandidates(Folder))
        Catch ex As Exception
            Logger.Error(ex, "数据转换器选择文件夹失败")
        End Try
    End Sub

    Private Sub BtnScanAll_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnScanAll.Click
        Try
            RunConvert(ScanIniCandidates())
        Catch ex As Exception
            Logger.Error(ex, "数据转换器自动扫描失败")
            Hint("自动扫描失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

#End Region

#Region "查找与导入"

    ''' <summary>
    ''' 探测某个路径（文件或文件夹）对应的旧版 Setup.ini。
    ''' </summary>
    Private Shared Function FindIniCandidates(InputPath As String) As List(Of String)
        Dim Result As New List(Of String)
        Dim AddIfOk As Action(Of String) =
            Sub(P As String)
                If String.IsNullOrWhiteSpace(P) Then Return
                If IO.File.Exists(P) AndAlso Not Result.Any(Function(X) String.Equals(X, P, StringComparison.OrdinalIgnoreCase)) Then Result.Add(P)
            End Sub
        If IO.File.Exists(InputPath) Then
            If IO.Path.GetFileName(InputPath).Equals("Setup.ini", StringComparison.OrdinalIgnoreCase) Then
                AddIfOk(InputPath)
            Else
                Dim Folder As String = IO.Path.GetDirectoryName(InputPath)
                AddIfOk(IO.Path.Combine(Folder, "Setup.ini"))
                AddIfOk(IO.Path.Combine(Folder, "PCL\Setup.ini"))
                Dim Parent As String = IO.Path.GetDirectoryName(Folder)
                If Not String.IsNullOrEmpty(Parent) Then AddIfOk(IO.Path.Combine(Parent, "PCL\Setup.ini"))
            End If
        ElseIf IO.Directory.Exists(InputPath) Then
            AddIfOk(IO.Path.Combine(InputPath, "Setup.ini"))
            AddIfOk(IO.Path.Combine(InputPath, "PCL\Setup.ini"))
        End If
        Return Result
    End Function

    ''' <summary>
    ''' 扫描原版 PCL 的常见数据位置。
    ''' </summary>
    Private Shared Function ScanIniCandidates() As List(Of String)
        Dim Result As New List(Of String)
        Dim SelfPath As String = Paths.AppDataThenName.TrimEnd("\"c)
        Dim AddIfOk As Action(Of String) =
            Sub(P As String)
                If String.IsNullOrWhiteSpace(P) Then Return
                Try
                    If IO.Path.GetFullPath(P).TrimEnd("\"c).Equals(SelfPath, StringComparison.OrdinalIgnoreCase) Then Return
                Catch
                End Try
                If IO.File.Exists(P) AndAlso Not Result.Any(Function(X) String.Equals(X, P, StringComparison.OrdinalIgnoreCase)) Then Result.Add(P)
            End Sub
        '用户目录下的 AppData\PCL
        AddIfOk(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCL\Setup.ini"))
        AddIfOk(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCL\Setup.ini"))
        '桌面与用户目录
        AddIfOk(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "PCL\Setup.ini"))
        AddIfOk(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "PCL\Setup.ini"))
        '各固定磁盘根目录下的 PCL 与常见启动器目录
        Try
            For Each Drive As IO.DriveInfo In IO.DriveInfo.GetDrives()
                If Drive.DriveType <> IO.DriveType.Fixed OrElse Not Drive.IsReady Then Continue For
                Dim Root As String = Drive.RootDirectory.FullName
                For Each SubName As String In {"PCL", "PCL2", "Plain Craft Launcher 2"}
                    AddIfOk(IO.Path.Combine(Root, SubName & "\Setup.ini"))
                    AddIfOk(IO.Path.Combine(Root, SubName & "\PCL\Setup.ini"))
                Next
            Next
        Catch ex As Exception
            Logger.Warn(ex, "扫描磁盘根目录失败")
        End Try
        Return Result
    End Function

    ''' <summary>
    ''' 把找到的 Setup.ini 逐项写入当前设置。
    ''' </summary>
    Private Sub RunConvert(Inis As List(Of String))
        If Inis Is Nothing OrElse Inis.Count = 0 Then
            LabResult.Text = "没有找到旧版 PCL 的 Setup.ini。请直接把旧版 PCL 的 exe 拖进来，或手动选择它的程序文件夹。"
            Return
        End If
        Dim TotalSuccess As Integer = 0, TotalSkip As Integer = 0
        Dim Report As New Text.StringBuilder()
        For Each Ini As String In Inis
            Dim S As Integer = 0, K As Integer = 0
            Try
                For Each Line As String In IO.File.ReadAllLines(Ini, Text.Encoding.UTF8)
                    Dim T As String = Line.Trim()
                    If T = "" OrElse T.StartsWith("["c) OrElse T.StartsWith(";"c) Then Continue For
                    Dim Idx As Integer = T.IndexOf("="c)
                    If Idx <= 0 Then Continue For
                    Dim Key As String = T.Substring(0, Idx).Trim()
                    Dim Value As String = T.Substring(Idx + 1).Trim()
                    If Key = "" OrElse Not Settings.Entries.ContainsKey(Key) Then
                        K += 1
                        Continue For
                    End If
                    Try
                        Settings.SetSafe(Key, Value)
                        S += 1
                    Catch
                        K += 1
                    End Try
                Next
            Catch ex As Exception
                Logger.Error(ex, $"读取旧版配置失败：{Ini}")
                Report.AppendLine($"读取失败：{Ini}（{ex.Message}）")
                Continue For
            End Try
            TotalSuccess += S
            TotalSkip += K
            Report.AppendLine($"{Ini}{vbCrLf}  成功 {S} 项，跳过 {K} 项")
        Next
        LabResult.Text = $"转换完成：成功 {TotalSuccess} 项，跳过 {TotalSkip} 项。" & vbCrLf & vbCrLf & Report.ToString() &
                         vbCrLf & "部分设置需要重启启动器后才会完全生效。"
        Hint($"数据转换完成，成功 {TotalSuccess} 项", If(TotalSuccess > 0, HintType.Green, HintType.Red))
    End Sub

#End Region

End Class
