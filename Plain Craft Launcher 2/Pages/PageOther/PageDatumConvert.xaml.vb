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
                .Filter = "PCL 程序或配置|*.exe;Setup.ini;*.ini|所有文件|*.*",
                .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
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
    ''' 读取 ini 文本，自动处理 BOM 与 GBK 编码。
    ''' </summary>
    Private Shared Function ReadIniText(Path As String) As String
        Dim Bytes As Byte() = IO.File.ReadAllBytes(Path)
        Dim Txt As String = Nothing
        Try
            Txt = New Text.UTF8Encoding(False, True).GetString(Bytes)
        Catch
            Try
                Txt = Text.Encoding.GetEncoding(936).GetString(Bytes)
            Catch
                Txt = Text.Encoding.Default.GetString(Bytes)
            End Try
        End Try
        Return Txt.TrimStart(ChrW(&HFEFF))
    End Function

    ''' <summary>
    ''' 旧版 PCL 可能用过的注册表位置（本改版自己用的是 ModSecret.RegFolder，会跳过）。
    ''' </summary>
    Private Shared ReadOnly LegacyRegFolders As String() = {"PCL", "PCL2", "PCLDebug", "Plain Craft Launcher 2"}

    ''' <summary>
    ''' 只导入这些前缀，避免把本版界面外观之类的设置覆盖掉。
    ''' </summary>
    Private Shared ReadOnly LegacyRegPrefixes As String() = {
        "Login", "Launch", "CacheMs", "CacheNide", "CacheAuth", "UiBackground", "Music", "Link"
    }

    Private Shared Function ShouldImportFromRegistry(Key As String) As Boolean
        If Key.Equals("Identify", StringComparison.OrdinalIgnoreCase) Then Return False
        If Key.StartsWith("LaunchArgumentJava", StringComparison.OrdinalIgnoreCase) Then Return False
        Return LegacyRegPrefixes.Any(Function(P) Key.StartsWith(P, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' 把设置里存的 "$" 还原成启动器根目录。
    ''' </summary>
    Private Shared Function ExpandBasePath(Value As String) As String
        If String.IsNullOrEmpty(Value) Then Return Value
        If Value.Contains("$") Then Return Value.Replace("$", Paths.Base)
        Return Value
    End Function

    ''' <summary>
    ''' 把旧版的 Minecraft 文件夹追加到文件夹列表，不动当前选中的文件夹。
    ''' </summary>
    Private Shared Sub MergeFolderIntoList(FolderPath As String)
        Try
            Dim P As String = ExpandBasePath(FolderPath).Trim()
            If P = "" Then Return
            If Not P.EndsWith("\"c) Then P &= "\"
            Dim Current As String = Settings.Get(Of String)("LaunchFolders")
            If Current.Split("|"c).Any(Function(X) X.AfterFirst(">").TrimEnd("\"c).Equals(P.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)) Then Return
            Dim FolderName As String = IO.Path.GetFileName(P.TrimEnd("\"c))
            If String.IsNullOrWhiteSpace(FolderName) Then FolderName = "旧版文件夹"
            Settings.Set("LaunchFolders", If(Current = "", FolderName & ">" & P, Current & "|" & FolderName & ">" & P))
        Catch ex As Exception
            Logger.Warn(ex, "合并 Minecraft 文件夹失败")
        End Try
    End Sub

    ''' <summary>
    ''' 从旧版 PCL 的注册表里导入用户数据（用户名、账号缓存、皮肤、版本文件夹等）。
    ''' </summary>
    Private Function ImportLegacyRegistry(Report As Text.StringBuilder) As Integer
        Dim Count As Integer = 0
        For Each FolderName As String In LegacyRegFolders
            If FolderName.Equals(ModSecret.RegFolder, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim Rk As Microsoft.Win32.RegistryKey = Nothing
            Try
                Rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\" & FolderName)
                If Rk Is Nothing Then Continue For
                Dim LegacyIdentify As String = If(Rk.GetValue("Identify"), "").ToString()
                Dim S As Integer = 0
                For Each Name As String In Rk.GetValueNames()
                    Dim Entry As Settings.Setting = Nothing
                    If Not Settings.Entries.TryGetValue(Name, Entry) Then Continue For
                    If Not ShouldImportFromRegistry(Name) Then Continue For
                    Dim Raw As String = If(Rk.GetValue(Name) Is Nothing, "", Rk.GetValue(Name).ToString())
                    If Raw = "" Then Continue For
                    Dim Val As String = Raw
                    If Entry.Encrypted Then
                        Val = Settings.DecryptLegacy(Raw, LegacyIdentify)
                        If String.IsNullOrEmpty(Val) Then Continue For
                    End If
                    '旧版选中的游戏文件夹只并入列表，不覆盖当前选择，免得版本列表被换空
                    If Name.Equals("LaunchFolderSelect", StringComparison.OrdinalIgnoreCase) Then
                        MergeFolderIntoList(Val)
                        Continue For
                    End If
                    Try
                        Settings.Set(Name, ExpandBasePath(Val))
                        S += 1
                    Catch ex As Exception
                        Logger.Warn(ex, $"导入旧版设置失败：{Name}")
                    End Try
                Next
                Count += S
                If S > 0 Then Report.AppendLine($"注册表 Software\{FolderName}：导入 {S} 项用户数据")
            Catch ex As Exception
                Logger.Warn(ex, $"读取旧版注册表失败：Software\{FolderName}")
            Finally
                If Rk IsNot Nothing Then Rk.Dispose()
            End Try
        Next
        Return Count
    End Function

    ''' <summary>
    ''' 把找到的 Setup.ini 逐项写入当前设置（支持 Key:Value 与 Key=Value 两种写法）。
    ''' </summary>
    Private Sub RunConvert(Inis As List(Of String))
        If Inis Is Nothing OrElse Inis.Count = 0 Then
            LabResult.Text = "没有找到旧版 PCL 的 Setup.ini。请直接把旧版 PCL 的 exe 或它的 Setup.ini 拖进来，也可以手动选择程序文件夹。"
            Hint("没有找到可转换的配置文件", HintType.Red)
            Return
        End If

        '把设置键做成大小写不敏感的映射，避免旧版大小写不一致导致全部跳过
        Dim KeyMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each K As String In Settings.Entries.Keys
            KeyMap(K) = K
        Next

        Dim TotalSuccess As Integer = 0, TotalSkip As Integer = 0
        Dim UnknownKeys As New List(Of String)
        Dim Report As New Text.StringBuilder()
        For Each Ini As String In Inis
            Dim S As Integer = 0, K As Integer = 0
            Try
                For Each Line As String In ReadIniText(Ini).Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(CChar(vbLf))
                    Dim T As String = Line.Trim()
                    If T = "" OrElse T.StartsWith("["c) OrElse T.StartsWith(";"c) OrElse T.StartsWith("#"c) Then Continue For
                    '旧版 PCL 用 Key:Value，部分版本用 Key=Value，两种都认
                    Dim IdxEq As Integer = T.IndexOf("="c)
                    Dim IdxCol As Integer = T.IndexOf(":"c)
                    Dim Idx As Integer
                    If IdxEq < 0 Then
                        Idx = IdxCol
                    ElseIf IdxCol < 0 Then
                        Idx = IdxEq
                    Else
                        Idx = Math.Min(IdxEq, IdxCol)
                    End If
                    If Idx <= 0 Then Continue For
                    Dim Key As String = T.Substring(0, Idx).Trim()
                    Dim Value As String = T.Substring(Idx + 1).Trim()
                    Dim RealKey As String = Nothing
                    If Key = "" OrElse Not KeyMap.TryGetValue(Key, RealKey) Then
                        K += 1
                        If Key <> "" AndAlso UnknownKeys.Count < 8 Then UnknownKeys.Add(Key)
                        Continue For
                    End If
                    Try
                        '旧版选中的游戏文件夹只并入列表，不覆盖当前选择
                        If RealKey.Equals("LaunchFolderSelect", StringComparison.OrdinalIgnoreCase) Then
                            MergeFolderIntoList(Value)
                        Else
                            Settings.SetSafe(RealKey, Value)
                        End If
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
        Dim Extra As String = ""
        If UnknownKeys.Count > 0 Then
            Extra = vbCrLf & "当前版本里没有这些设置项（已跳过）：" & String.Join("、", UnknownKeys)
        End If
        '再扫一遍旧版注册表：用户名、账号缓存、皮肤、版本文件夹都在这里
        Dim RegCount As Integer = ImportLegacyRegistry(Report)
        LabResult.Text = $"转换完成：配置文件 {TotalSuccess} 项，用户数据 {RegCount} 项，跳过 {TotalSkip} 项。" & vbCrLf & vbCrLf &
                         Report.ToString() & Extra &
                         vbCrLf & "重启启动器后，用户名、登录状态和版本列表就会是新版的了。"
        If TotalSuccess + RegCount > 0 Then
            Hint($"数据转换完成，共导入 {TotalSuccess + RegCount} 项", HintType.Green)
        Else
            Hint("配置文件读到了，但没有能匹配上的设置项", HintType.Red)
        End If
    End Sub

#End Region

End Class
