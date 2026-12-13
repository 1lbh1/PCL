Imports System.Text

''' <summary>
''' PCL（改版）反馈页：在启动器里写反馈，提交时填好新建 Issue 的内容，并列出最近的反馈。
''' </summary>
Public Class PageOtherFeedback

    Private Const IssueRepo As String = "1lbh1/PCL-Cloud"
    Private Const IssuesUrl As String = "https://github.com/1lbh1/PCL-Cloud/issues"

    Private IsLoaded As Boolean = False

    Private Sub PageOtherFeedback_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        If IsLoaded Then Return
        IsLoaded = True
        RefreshIssues()
    End Sub

#Region "提交"

    Private Sub BtnSubmit_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnSubmit.Click
        Dim Title As String = TextTitle.Text.Trim()
        Dim Body As String = TextBody.Text.Trim()
        If Title = "" Then
            Hint("先写个标题", HintType.Red)
            TextTitle.Focus()
            Return
        End If
        If Body = "" Then
            Hint("详细描述也写一下吧", HintType.Red)
            TextBody.Focus()
            Return
        End If

        Dim Kind As String = "问题 / Bug"
        If RadioSuggest.Checked Then Kind = "建议"
        If RadioOther.Checked Then Kind = "其他"

        Dim Full As New StringBuilder()
        Full.AppendLine($"【{Kind}】")
        Full.AppendLine(Body)
        Full.AppendLine()
        Full.AppendLine("---")
        Full.AppendLine($"启动器版本：{VersionDisplay}（{VersionBaseName} / {VersionCode}）")
        Full.AppendLine($"系统：{My.Computer.Info.OSFullName}")
        Full.AppendLine($"游戏文件夹：{If(McFolderSelected, "已设置", "未设置")}")
        If CheckLog.Checked Then
            Dim LogText As String = ReadLogTail()
            If LogText <> "" Then
                Full.AppendLine()
                Full.AppendLine("日志（末段）：")
                Full.AppendLine("```")
                Full.AppendLine(LogText)
                Full.AppendLine("```")
            End If
        End If

        Dim Content As String = Full.ToString()
        If Content.Length > 6000 Then Content = Content.Substring(0, 6000) & vbCrLf & "……（内容过长已截断）"

        '太长就别拼进网址了，靠剪贴板
        If Content.Length > 3000 Then Content = Content.Substring(0, 3000) & vbCrLf & "……（内容过长已截断）"

        ClipboardSet(Content)
        Dim Url As String = $"https://github.com/{IssueRepo}/issues/new?title={StringUtils.UrlEscape(Title)}&body={StringUtils.UrlEscape(Content)}"
        LabStatus.Text = "内容已经复制到剪贴板，浏览器里打开的新建反馈页也已经填好，点 Create 就能提交。"
        Hint("已复制反馈内容，浏览器里点一下提交就好", HintType.Green)
        OpenWebsite(Url)
    End Sub

    ''' <summary>
    ''' 取最近日志的末尾部分。
    ''' </summary>
    Private Function ReadLogTail() As String
        Try
            Dim LogPath As String = Paths.Base & "PCL\Log1.txt"
            If Not IO.File.Exists(LogPath) Then Return ""
            Dim Lines As String() = IO.File.ReadAllLines(LogPath, Text.Encoding.UTF8)
            Dim Take As Integer = Math.Min(Lines.Length, 80)
            Return String.Join(vbCrLf, Lines.Skip(Lines.Length - Take).ToArray())
        Catch ex As Exception
            Logger.Warn(ex, "读取日志失败")
            Return ""
        End Try
    End Function

    Private Sub BtnIssues_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnIssues.Click
        OpenWebsite(IssuesUrl)
    End Sub

    Private Sub BtnLogFolder_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnLogFolder.Click
        Try
            OpenExplorer(Paths.Base & "PCL\Log1.txt")
        Catch ex As Exception
            Logger.Warn(ex, "打开日志文件夹失败")
        End Try
    End Sub

#End Region

#Region "反馈列表"

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Hint("正在刷新反馈列表……", Log:=False)
        RefreshIssues()
    End Sub

    Private Sub RefreshIssues()
        RunInNewThread(
            Sub()
                Try
                    Dim Items As New List(Of KeyValuePair(Of String, String))
                    Using Client As New System.Net.WebClient()
                        Client.Headers.Add("User-Agent", "PCL-Rev")
                        Client.Encoding = Text.Encoding.UTF8
                        Dim Json As String = Client.DownloadString($"https://api.github.com/repos/{IssueRepo}/issues?state=all&per_page=10&sort=created&direction=desc")
                        Dim Arr As JArray = JArray.Parse(Json)
                        For Each Token As JToken In Arr
                            If Token("pull_request") IsNot Nothing Then Continue For
                            Dim Title As String = If(Token("title")?.ToString, "")
                            Dim Num As String = If(Token("number")?.ToString, "")
                            Dim State As String = If(Token("state")?.ToString, "")
                            If Title = "" Then Continue For
                            Items.Add(New KeyValuePair(Of String, String)($"{If(State = "open", "● 进行中", "○ 已完成")}　#{Num}　{Title}", If(Token("html_url")?.ToString, "")))
                        Next
                    End Using
                    RunInUi(
                        Sub()
                            PanList.Children.Clear()
                            LabListEmpty.Visibility = If(Items.Count = 0, Visibility.Visible, Visibility.Collapsed)
                            LabListEmpty.Text = "还没有反馈，来提交第一条吧"
                            For Each Item In Items
                                Dim Row As New Grid
                                Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                                Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                                Dim Block As New TextBlock With {
                                    .Text = Item.Key,
                                    .FontSize = 12.5,
                                    .Margin = New Thickness(0, 6, 8, 6),
                                    .TextWrapping = TextWrapping.Wrap,
                                    .VerticalAlignment = VerticalAlignment.Center
                                }
                                Grid.SetColumn(Block, 0)
                                Row.Children.Add(Block)
                                Dim Url As String = Item.Value
                                If Url <> "" Then
                                    Dim Btn As New MyButton With {
                                        .Text = "查看",
                                        .Padding = New Thickness(13, 3, 13, 3),
                                        .VerticalAlignment = VerticalAlignment.Center
                                    }
                                    AddHandler Btn.Click, Sub(sender As Object, e As Object)
                                                              OpenWebsite(Url)
                                                          End Sub
                                    Grid.SetColumn(Btn, 1)
                                    Row.Children.Add(Btn)
                                End If
                                PanList.Children.Add(Row)
                            Next
                        End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "读取反馈列表失败")
                    RunInUi(Sub() LabListEmpty.Text = "读取反馈列表失败，可以点「查看反馈列表」直接去网页看")
                End Try
            End Sub, "FeedbackIssues")
    End Sub

#End Region

End Class
