Imports System.IO
Imports System.IO.Compression

''' <summary>
''' 版本设置 → 资源包 / 数据包 / 光影管理：列出已安装的文件，显示图标，支持启用、禁用、删除和打开文件夹。
''' </summary>
Public Class PageInstanceFiles

    ''' <summary>当前显示的分类：ResourcePack、DataPack 或 Shader。</summary>
    Public Kind As ResourceTypes = ResourceTypes.ResourcePack

    Private Class FileItem
        Public Path As String
        Public Folder As String
        Public World As String
        Public DisplayName As String
        Public IsEnabled As Boolean
        Public IsFolder As Boolean
        Public Size As Long
    End Class

    Private Sub ReloadOnEnter() Handles Me.PageEnter
        PanBack.ScrollToHome()
        Reload()
    End Sub

    Private Function KindTitle() As String
        Select Case Kind
            Case ResourceTypes.ResourcePack : Return "资源包管理"
            Case ResourceTypes.DataPack : Return "数据包管理"
            Case ResourceTypes.Shader : Return "光影管理"
            Case Else : Return "资源管理"
        End Select
    End Function

    Private Function KindFallbackLogo() As String
        Select Case Kind
            Case ResourceTypes.ResourcePack : Return PathImage & "Blocks/Grass.png"
            Case ResourceTypes.DataPack : Return PathImage & "Blocks/CommandBlock.png"
            Case ResourceTypes.Shader : Return PathImage & "Blocks/RedstoneLampOn.png"
            Case Else : Return PathImage & "Icons/NoIcon.png"
        End Select
    End Function

    Private Function BaseFolder() As String
        If PageInstanceLeft.Instance Is Nothing Then Return Nothing
        Dim Root As String = PageInstanceLeft.Instance.PathIndie
        Select Case Kind
            Case ResourceTypes.ResourcePack : Return Root & "resourcepacks\"
            Case ResourceTypes.DataPack : Return Root & "datapacks\"
            Case ResourceTypes.Shader : Return Root & "shaderpacks\"
            Case Else : Return Root
        End Select
    End Function

    ''' <summary>返回需要扫描的文件夹列表（文件夹路径, 所属世界名；数据包按存档分别扫描）。</summary>
    Private Function GetScanFolders() As List(Of (Folder As String, World As String))
        Dim Result As New List(Of (Folder As String, World As String))
        Dim Root As String = PageInstanceLeft.Instance?.PathIndie
        If String.IsNullOrEmpty(Root) Then Return Result
        If Kind <> ResourceTypes.DataPack Then
            Result.Add((BaseFolder(), ""))
            Return Result
        End If
        Result.Add((Root & "datapacks\", ""))
        Try
            Dim Saves As String = Root & "saves\"
            If Directory.Exists(Saves) Then
                For Each WorldDir As String In Directory.GetDirectories(Saves)
                    Dim PackDir As String = Path.Combine(WorldDir, "datapacks")
                    If Directory.Exists(PackDir) Then Result.Add((PackDir & "\", Path.GetFileName(WorldDir)))
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "扫描数据包目录失败")
        End Try
        Return Result
    End Function

    Public Sub Reload()
        PanList.Children.Clear()
        LabTitle.Text = KindTitle()
        Dim Folder As String = BaseFolder()
        If PageInstanceLeft.Instance Is Nothing OrElse Folder Is Nothing Then
            LabPath.Text = "未选择版本"
            LabEmpty.Text = "没有选中任何版本"
            LabEmpty.Visibility = Visibility.Visible
            Return
        End If
        If Kind = ResourceTypes.DataPack Then
            LabPath.Text = "游戏目录：" & Folder & "；存档里的数据包也会一起显示"
        Else
            LabPath.Text = "游戏目录：" & Folder
        End If

        Dim Items As New List(Of FileItem)
        For Each Scan In GetScanFolders()
            If Not Directory.Exists(Scan.Folder) Then Continue For
            Try
                For Each EntryPath As String In Directory.GetFileSystemEntries(Scan.Folder)
                    Dim Name As String = Path.GetFileName(EntryPath)
                    If String.IsNullOrEmpty(Name) OrElse Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) OrElse Name = ".gitkeep" Then Continue For
                    Dim IsFolder As Boolean = Directory.Exists(EntryPath)
                    Dim Enabled As Boolean = True
                    Dim Display As String = Name
                    If Display.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) Then
                        Enabled = False
                        Display = Display.Substring(0, Display.Length - ".disabled".Length)
                    End If
                    If Not IsFolder Then
                        Dim Ext As String = Path.GetExtension(Display).ToLowerInvariant()
                        If Ext <> ".zip" AndAlso Ext <> ".jar" AndAlso Ext <> ".mcpack" Then Continue For
                    End If
                    Dim Size As Long = 0
                    If Not IsFolder Then
                        Try : Size = New FileInfo(EntryPath).Length : Catch : End Try
                    End If
                    Items.Add(New FileItem With {
                        .Path = EntryPath,
                        .Folder = Scan.Folder,
                        .World = Scan.World,
                        .DisplayName = Display,
                        .IsEnabled = Enabled,
                        .IsFolder = IsFolder,
                        .Size = Size
                    })
                Next
            Catch ex As Exception
                Logger.Warn(ex, $"扫描资源目录失败：{Scan.Folder}")
            End Try
        Next

        Items = Items.OrderByDescending(Function(i) i.IsEnabled).ThenBy(Function(i) If(i.World, "")).ThenBy(Function(i) i.DisplayName, StringComparer.OrdinalIgnoreCase).ToList
        If Items.Count = 0 Then
            LabEmpty.Text = $"还没有安装任何{KindTitle().Replace("管理", "")}，可以点上面的「下载新资源」或把文件放进文件夹"
            LabEmpty.Visibility = Visibility.Visible
            Return
        End If
        LabEmpty.Visibility = Visibility.Collapsed
        For Each Item In Items
            Dim Row As New MyListItem With {
                .Title = If(String.IsNullOrEmpty(Item.World), Item.DisplayName, $"[{Item.World}] {Item.DisplayName}"),
                .Info = If(Item.IsEnabled, "已启用", "已禁用") & "　·　" & If(Item.IsFolder, "文件夹", StringUtils.FormatByteSize(Item.Size)),
                .Type = MyListItem.CheckType.Clickable,
                .Height = 48,
                .MinPaddingRight = 30,
                .Margin = New Thickness(0, 0, 0, 5),
                .Logo = GetIconPath(Item)
            }
            Dim Btns As New List(Of MyIconButton)
            '启用/禁用
            Dim BtnToggle As New MyIconButton With {
                .ToolTip = If(Item.IsEnabled, "禁用", "启用"),
                .Height = 22, .Width = 22, .LogoScale = 0.85, .Margin = New Thickness(0, 0, 6, 0),
                .Logo = If(Item.IsEnabled,
                    "M512 0a512 512 0 1 0 512 512A512 512 0 0 0 512 0z m0 921.6a409.6 409.6 0 1 1 409.6-409.6 409.6 409.6 0 0 1-409.6 409.6z M716.8 339.968l-256 253.44L328.192 460.8A51.2 51.2 0 0 0 256 532.992l168.448 168.96a51.2 51.2 0 0 0 72.704 0l289.28-289.792A51.2 51.2 0 0 0 716.8 339.968z",
                    "M508 990.4c-261.6 0-474.4-212-474.4-474.4S246.4 41.6 508 41.6s474.4 212 474.4 474.4S769.6 990.4 508 990.4zM508 136.8c-209.6 0-379.2 169.6-379.2 379.2 0 209.6 169.6 379.2 379.2 379.2s379.2-169.6 379.2-379.2C887.2 306.4 717.6 136.8 508 136.8zM697.6 563.2 318.4 563.2c-26.4 0-47.2-21.6-47.2-47.2 0-26.4 21.6-47.2 47.2-47.2l379.2 0c26.4 0 47.2 21.6 47.2 47.2C744.8 542.4 724 563.2 697.6 563.2z")
            }
            AddHandler BtnToggle.Click, Sub(s As Object, ev As EventArgs) ToggleItem(Item)
            Btns.Add(BtnToggle)
            '打开所在文件夹
            Dim BtnFolder As New MyIconButton With {
                .ToolTip = "打开所在文件夹", .Height = 22, .Width = 22, .LogoScale = 0.85, .Margin = New Thickness(0, 0, 6, 0),
                .Logo = "F1 M1,3 L7,3 L9,5 L17,5 L17,15 L1,15 Z M2.5,6.5 L2.5,13.5 L15.5,13.5 L15.5,6.5 Z"
            }
            AddHandler BtnFolder.Click, Sub(s As Object, ev As EventArgs) OpenFolder(Item.Folder)
            Btns.Add(BtnFolder)
            '删除
            Dim BtnDelete As New MyIconButton With {
                .ToolTip = "删除", .Height = 22, .Width = 22, .LogoScale = 0.8, .Theme = MyIconButton.Themes.Red, .Margin = New Thickness(0, 0, 2, 0),
                .Logo = "M520.192 0C408.43 0 317.44 82.87 313.563 186.734H52.736c-29.038 0-52.663 21.943-52.663 49.079s23.625 49.152 52.663 49.152h58.075v550.473c0 103.35 75.118 187.757 167.717 187.757h472.43c92.599 0 167.716-83.894 167.716-187.757V285.477h52.59c29.038 0 52.59-21.943 52.663-49.08-0.073-27.135-23.625-49.151-52.663-49.151H726.235C723.237 83.017 631.955 0 520.192 0zM404.846 177.957c3.803-50.03 50.176-89.015 107.447-89.015 57.197 0 103.57 38.985 106.788 89.015H404.92zM284.379 933.669c-33.353 0-69.997-39.351-69.997-95.525v-549.01H833.39v549.522c0 56.247-36.645 95.525-69.998 95.525H284.379v-0.512z M357.23 800.695a48.274 48.274 0 0 0 47.616-49.006V471.7a48.274 48.274 0 0 0-47.543-49.08 48.274 48.274 0 0 0-47.69 49.006V751.69c0 27.282 20.846 49.006 47.617 49.006z m166.62 0a48.274 48.274 0 0 0 47.688-49.006V471.7a48.274 48.274 0 0 0-47.689-49.08 48.274 48.274 0 0 0-47.543 49.006V751.69c0 27.282 21.431 49.006 47.543 49.006z m142.92 0a48.274 48.274 0 0 0 47.543-49.006V471.7a48.274 48.274 0 0 0-47.543-49.08 48.274 48.274 0 0 0-47.616 49.006V751.69c0 27.282 20.773 49.006 47.543 49.006z"
            }
            AddHandler BtnDelete.Click, Sub(s As Object, ev As EventArgs) DeleteItem(Item)
            Btns.Add(BtnDelete)
            Row.Buttons = Btns
            PanList.Children.Add(Row)
        Next
    End Sub

    ''' <summary>优先读取资源包/数据包 zip 或文件夹内的 pack.png 作为图标，没有就用分类默认图标。</summary>
    Private Function GetIconPath(Item As FileItem) As String
        Try
            Dim CacheDir As String = PathTemp & "InstanceResourceIcons\"
            Directory.CreateDirectory(CacheDir)
            Dim Stamp As Long = 0
            If Item.IsFolder Then
                Stamp = New DirectoryInfo(Item.Path).LastWriteTimeUtc.Ticks
            Else
                Stamp = New FileInfo(Item.Path).LastWriteTimeUtc.Ticks
            End If
            Dim Dest As String = CacheDir & (Item.Path.ToLowerInvariant() & "|" & Stamp).GetStableHashCode() & ".png"
            If File.Exists(Dest) Then Return Dest
            Dim Bytes As Byte() = Nothing
            If Item.IsFolder Then
                Dim PackPng As String = Path.Combine(Item.Path, "pack.png")
                If File.Exists(PackPng) Then Bytes = File.ReadAllBytes(PackPng)
            Else
                Using Zip As ZipArchive = ZipFile.OpenRead(Item.Path)
                    Dim Entry = Zip.Entries.FirstOrDefault(Function(e) e.FullName.Equals("pack.png", StringComparison.OrdinalIgnoreCase))
                    If Entry IsNot Nothing Then
                        Using S As Stream = Entry.Open()
                            Using Ms As New MemoryStream()
                                S.CopyTo(Ms)
                                Bytes = Ms.ToArray()
                            End Using
                        End Using
                    End If
                End Using
            End If
            If Bytes IsNot Nothing AndAlso Bytes.Length > 0 Then
                File.WriteAllBytes(Dest, Bytes)
                Return Dest
            End If
        Catch ex As Exception
            Logger.Warn(ex, $"读取资源图标失败：{Item.Path}")
        End Try
        Return KindFallbackLogo()
    End Function

    Private Sub ToggleItem(Item As FileItem)
        Try
            Dim NewPath As String
            If Item.IsEnabled Then
                NewPath = Item.Path & ".disabled"
            Else
                NewPath = Item.Path.Substring(0, Item.Path.Length - ".disabled".Length)
            End If
            If File.Exists(NewPath) OrElse Directory.Exists(NewPath) Then
                Hint("目标文件已经存在，无法切换启用状态", HintType.Red)
                Return
            End If
            If Item.IsFolder Then
                Directory.Move(Item.Path, NewPath)
            Else
                File.Move(Item.Path, NewPath)
            End If
            Reload()
            Hint($"已{(If(Item.IsEnabled, "禁用", "启用"))} {Item.DisplayName}", HintType.Blue)
        Catch ex As Exception
            Logger.Error(ex, "切换资源启用状态失败", LogBehavior.Alert)
        End Try
    End Sub

    Private Sub DeleteItem(Item As FileItem)
        If MyMsgBox($"确定要删除 {Item.DisplayName} 吗？删除后无法恢复。", "删除资源", "删除", "取消", IsWarn:=True) <> 1 Then Return
        Try
            If Item.IsFolder Then
                Directory.Delete(Item.Path, True)
            Else
                File.Delete(Item.Path)
            End If
            Reload()
            Hint($"已删除 {Item.DisplayName}", HintType.Blue)
        Catch ex As Exception
            Logger.Error(ex, "删除资源失败", LogBehavior.Alert)
        End Try
    End Sub

    Private Sub OpenFolder(Folder As String)
        Try
            Directory.CreateDirectory(Folder)
            OpenExplorer(Folder)
        Catch ex As Exception
            Logger.Error(ex, "打开资源文件夹失败", LogBehavior.Alert)
        End Try
    End Sub

    Private Sub BtnOpenFolder_Click(sender As Object, e As EventArgs) Handles BtnOpenFolder.Click
        Dim Folder As String = BaseFolder()
        If Folder Is Nothing Then Return
        OpenFolder(Folder)
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As EventArgs) Handles BtnRefresh.Click
        Reload()
    End Sub

    Private Sub BtnDownload_Click(sender As Object, e As EventArgs) Handles BtnDownload.Click
        PageResource.TargetInstance = PageInstanceLeft.Instance
        Select Case Kind
            Case ResourceTypes.ResourcePack : FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadResourcePack)
            Case ResourceTypes.DataPack : FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadDataPack)
            Case ResourceTypes.Shader : FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadShader)
        End Select
    End Sub

End Class
