''' <summary>
''' 版本设置 → 服务器列表：不用进游戏，直接在启动器里改这个版本的多人游戏列表（servers.dat）。
''' </summary>
Public Class PageInstanceServer

    Private Sub PageInstanceServer_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        Reload()
    End Sub

    ''' <summary>
    ''' 当前版本对应的 servers.dat 路径（服务器列表跟随游戏目录，版本隔离时就在版本文件夹里）。
    ''' </summary>
    Private ReadOnly Property ServerFile As String
        Get
            If PageInstanceLeft.Instance Is Nothing Then Return Nothing
            Return PageInstanceLeft.Instance.PathIndie & "servers.dat"
        End Get
    End Property

    ''' <summary>
    ''' 重新载入并显示服务器列表。
    ''' </summary>
    Private Sub Reload()
        PanList.Children.Clear()
        Dim Items As New List(Of KeyValuePair(Of String, String))
        Try
            Dim Path As String = ServerFile
            If Path IsNot Nothing AndAlso IO.File.Exists(Path) Then Items = NbtReadServers(Path)
        Catch ex As Exception
            Logger.Warn(ex, "读取服务器列表失败")
        End Try
        LabEmpty.Visibility = If(Items.Count = 0, Visibility.Visible, Visibility.Collapsed)
        For Each Item As KeyValuePair(Of String, String) In Items
            Dim Row As New MyListItem With {
                .Title = Item.Value,
                .Info = Item.Key,
                .Type = MyListItem.CheckType.Clickable,
                .Height = 42,
                .MinPaddingRight = 30,
                .Margin = New Thickness(0, 0, 0, 4)
            }
            Dim Btn As New MyIconButton With {
                .ToolTip = "从列表里删除",
                .Height = 22,
                .Width = 22,
                .LogoScale = 0.8,
                .Theme = MyIconButton.Themes.Red,
                .Margin = New Thickness(0, 0, 6, 0),
                .Logo = "F1 M2,0 L0,2 8,10 0,18 2,20 10,12 18,20 20,18 12,10 20,2 18,0 10,8 2,0"
            }
            AddHandler Btn.Click, Sub(s As Object, ev As EventArgs) RemoveServer(Item.Key, Item.Value)
            Row.Buttons = {Btn}
            PanList.Children.Add(Row)
        Next
    End Sub

    ''' <summary>
    ''' 添加服务器：名称可不填，地址必填；同一个地址只更新名字，不重复添加。
    ''' </summary>
    Private Sub BtnAdd_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnAdd.Click
        Dim Ip As String = TextServerIp.Text.Trim()
        If Ip = "" Then
            Hint("服务器地址是必填的", HintType.Red)
            TextServerIp.Focus()
            Return
        End If
        Dim Name As String = TextServerName.Text.Trim()
        If Name = "" Then Name = "我的世界服务器"
        Try
            Dim Path As String = ServerFile
            If Path Is Nothing Then
                Hint("没有选中任何版本", HintType.Red)
                Return
            End If
            DirectoryUtils.Create(IO.Path.GetDirectoryName(Path) & "\")
            Dim Items As New List(Of KeyValuePair(Of String, String))
            If IO.File.Exists(Path) Then
                Try
                    Items = NbtReadServers(Path)
                Catch ex As Exception
                    Logger.Warn(ex, "读取 servers.dat 失败，将重建")
                End Try
            End If
            Dim Found As Boolean = False
            For i As Integer = 0 To Items.Count - 1
                If Items(i).Key = Ip Then
                    Items(i) = New KeyValuePair(Of String, String)(Ip, Name)
                    Found = True
                End If
            Next
            If Not Found Then Items.Add(New KeyValuePair(Of String, String)(Ip, Name))
            NbtWriteServers(Path, Items, ShouldUseGzipServers(IO.Path.GetDirectoryName(Path) & "\"))
            TextServerIp.Text = ""
            TextServerName.Text = ""
            Reload()
            Hint($"已添加 {Name}（{Ip}），进游戏就能看到", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "添加服务器失败", LogBehavior.Alert)
        End Try
    End Sub

    ''' <summary>
    ''' 从列表里删掉一个服务器。
    ''' </summary>
    Private Sub RemoveServer(Ip As String, Name As String)
        Try
            Dim Path As String = ServerFile
            If Path Is Nothing OrElse Not IO.File.Exists(Path) Then Return
            Dim Items As List(Of KeyValuePair(Of String, String)) = NbtReadServers(Path)
            Items.RemoveAll(Function(It) It.Key = Ip)
            NbtWriteServers(Path, Items, ShouldUseGzipServers(IO.Path.GetDirectoryName(Path) & "\"))
            Reload()
            Hint($"已删除 {Name}", HintType.Blue)
        Catch ex As Exception
            Logger.Error(ex, "删除服务器失败", LogBehavior.Alert)
        End Try
    End Sub

End Class