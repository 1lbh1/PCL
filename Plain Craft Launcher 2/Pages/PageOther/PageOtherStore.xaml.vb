Imports System.IO
Imports System.Net
Imports System.Security.Cryptography
Imports System.Text

''' <summary>
''' PCL 资源中心：检查 GitHub 连接、上传模组 / 整合包 / 数据包 / 资源包 / 光影、查看已上传内容。
''' </summary>
Public Class PageOtherStore

    Private Const StoreRepo As String = "1lbh1/PCL-Store"
    Private Const StoreBranch As String = "main"

    Private IsLoaded As Boolean = False
    Private SelectedFile As String = Nothing

    Private Sub PageOtherStore_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        If IsLoaded Then Return
        IsLoaded = True
        ComboLoader.ItemsSource = New String() {"Fabric", "Forge", "NeoForge", "Quilt", "原版（无加载器）"}
        ComboLoader.SelectedIndex = 0
        CheckConnection()
    End Sub

#Region "令牌与请求"

    ''' <summary>
    ''' 读取本机保存的 GitHub 令牌（DPAPI 十六进制文件）。
    ''' </summary>
    Private Shared Function GetToken() As String
        Try
            Dim FilePath As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".github_token_1lbh1.dat")
            If Not File.Exists(FilePath) Then Return ""
            Dim Hex As String = File.ReadAllText(FilePath).Trim()
            Dim Bytes As Byte() = New Byte(Hex.Length \ 2 - 1) {}
            For i As Integer = 0 To Bytes.Length - 1
                Bytes(i) = Convert.ToByte(Hex.Substring(i * 2, 2), 16)
            Next
            Dim Plain As Byte() = ProtectedData.Unprotect(Bytes, Nothing, DataProtectionScope.CurrentUser)
            Dim Text As String = Encoding.Unicode.GetString(Plain).Trim(ChrW(0))
            Dim Match As RegularExpressions.Match = RegularExpressions.Regex.Match(Text, "github_pat_[A-Za-z0-9_]+")
            If Match.Success Then Return Match.Value
            Return ""
        Catch ex As Exception
            Logger.Warn(ex, "读取 GitHub 令牌失败")
            Return ""
        End Try
    End Function

    Private Shared Function Request(Method As String, Url As String, Body As String) As String
        Dim Token As String = GetToken()
        If Token = "" Then Throw New Exception("没有找到本机保存的 GitHub 令牌，请先登录一次。")
        Dim Req As HttpWebRequest = DirectCast(WebRequest.Create(Url), HttpWebRequest)
        Req.Method = Method
        Req.UserAgent = "PCL-Store"
        Req.Accept = "application/vnd.github+json"
        Req.Headers.Add("Authorization", "Bearer " & Token)
        Req.Timeout = 20000
        Req.ReadWriteTimeout = 120000
        If Body IsNot Nothing Then
            Dim Data As Byte() = Encoding.UTF8.GetBytes(Body)
            Req.ContentType = "application/json"
            Req.ContentLength = Data.Length
            Using Stream As Stream = Req.GetRequestStream()
                Stream.Write(Data, 0, Data.Length)
            End Using
        End If
        Try
            Using Resp As HttpWebResponse = DirectCast(Req.GetResponse(), HttpWebResponse)
                Using Reader As New StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Return Reader.ReadToEnd()
                End Using
            End Using
        Catch ex As WebException
            Dim Resp As HttpWebResponse = TryCast(ex.Response, HttpWebResponse)
            If Resp IsNot Nothing Then
                Using Reader As New StreamReader(Resp.GetResponseStream(), Encoding.UTF8)
                    Dim Detail As String = Reader.ReadToEnd()
                    If Detail.Length > 200 Then Detail = Detail.Substring(0, 200)
                    Throw New Exception($"GitHub 返回 {CInt(Resp.StatusCode)}：{Detail}")
                End Using
            End If
            Throw
        End Try
    End Function

#End Region

#Region "连接与列表"

    Private Sub SetStatus(Text As String, Ok As Boolean)
        RunInUi(Sub()
                    LabStatus.Text = Text
                    LabStatus.Foreground = If(Ok, New MyColor(46, 139, 87), New MyColor(200, 60, 60))
                End Sub)
    End Sub

    Private Sub CheckConnection()
        SetStatus("正在检查 GitHub 连接……", True)
        RunInNewThread(
            Sub()
                Try
                    Dim Resp As String = Request("GET", $"https://api.github.com/repos/{StoreRepo}", Nothing)
                    Dim Obj As JObject = JObject.Parse(Resp)
                    SetStatus($"GitHub 已连接：{Obj("full_name")}（分类目录 {FolderCount()} 个）", True)
                    RefreshList()
                Catch ex As Exception
                    SetStatus("GitHub 连接失败：" & ex.Message & "，请检查网络或令牌权限。", False)
                End Try
            End Sub, "StoreCheck")
    End Sub

    Private Function FolderCount() As Integer
        Return 5
    End Function

    Private Function SelectedFolder() As String
        If RadioPack.Checked Then Return "modpacks"
        If RadioData.Checked Then Return "datapacks"
        If RadioResource.Checked Then Return "resourcepacks"
        If RadioShader.Checked Then Return "shaders"
        Return "mods"
    End Function

    Private Function CategoryName(Folder As String) As String
        Select Case Folder
            Case "modpacks" : Return "整合包"
            Case "datapacks" : Return "数据包"
            Case "resourcepacks" : Return "资源包"
            Case "shaders" : Return "光影"
            Case Else : Return "模组"
        End Select
    End Function

    Private Sub RefreshList()
        Try
            Dim All As New List(Of String)
            For Each Folder As String In {"mods", "modpacks", "datapacks", "resourcepacks", "shaders"}
                Try
                    Dim Resp As String = Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{Folder}?ref={StoreBranch}", Nothing)
                    Dim Arr As JArray = JArray.Parse(Resp)
                    For Each Item As JToken In Arr
                        Dim Name As String = If(Item("name")?.ToString, "")
                        If Name = ".gitkeep" OrElse Name = "" Then Continue For
                        If Name.EndsWithF(".info.json") Then Continue For
                        Dim Size As Long = If(Item("size")?.ToObject(Of Long), 0)
                        All.Add($"{Name}　·　{CategoryName(Folder)}　·　{Math.Round(Size / 1024 / 1024, 1)} MB")
                    Next
                Catch ex As Exception
                    Logger.Warn(ex, $"读取资源目录失败：{Folder}")
                End Try
            Next
            RunInUi(Sub()
                        PanList.Children.Clear()
                        LabListEmpty.Visibility = If(All.Count = 0, Visibility.Visible, Visibility.Collapsed)
                        For Each Line As String In All
                            Dim Block As New TextBlock With {
                                .Text = Line,
                                .FontSize = 12.5,
                                .Margin = New Thickness(0, 4, 0, 4),
                                .TextWrapping = TextWrapping.Wrap
                            }
                            PanList.Children.Add(Block)
                        Next
                    End Sub)
        Catch ex As Exception
            Logger.Warn(ex, "刷新资源列表失败")
        End Try
    End Sub

#End Region

#Region "上传"

    Private Sub BtnPickFile_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnPickFile.Click
        Try
            Dim Dlg As New Microsoft.Win32.OpenFileDialog With {
                .Title = "选择要上传的文件",
                .Filter = "压缩包与模组|*.zip;*.jar;*.7z;*.mrpack|所有文件|*.*",
                .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            }
            If Dlg.ShowDialog() = True Then
                SelectedFile = Dlg.FileName
                Dim Info As New FileInfo(SelectedFile)
                LabFile.Text = $"已选择：{Info.Name}（{Math.Round(Info.Length / 1024 / 1024, 1)} MB）"
            End If
        Catch ex As Exception
            Logger.Error(ex, "选择上传文件失败")
        End Try
    End Sub

    Private Sub BtnUpload_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnUpload.Click
        If SelectedFile Is Nothing OrElse Not File.Exists(SelectedFile) Then
            Hint("请先选择要上传的文件", HintType.Red)
            Return
        End If
        Dim Name As String = TextName.Text.Trim()
        If Name = "" Then
            Hint("先填一下名称", HintType.Red)
            Return
        End If

        'MC 版本与加载器都是必填，不然没法判断该装到哪个版本上
        Dim McVer As String = TextMcVer.Text.Trim()
        If McVer = "" Then
            Hint("请填写这个作品支持的 MC 版本，多个用逗号分隔", HintType.Red)
            TextMcVer.Focus()
            Return
        End If
        Dim Loader As String = ""
        If ComboLoader.SelectedItem IsNot Nothing Then Loader = ComboLoader.SelectedItem.ToString.Trim
        If Loader = "" Then
            Hint("请选择这个作品的加载器", HintType.Red)
            Return
        End If

        '模组必须支持中文；没有汉化就要先同意由资源中心来汉化
        Dim Folder As String = SelectedFolder()
        If Folder = "mods" AndAlso Not CheckChinese.Checked Then
            If Not CheckAgree.Checked Then
                MyMsgBox("这个模组还没有中文支持，暂时不能直接上架。" & vbCrLf & vbCrLf &
                         "如果同意由 PCL 资源中心为它提供汉化（包含之后的所有版本），请勾选下面的同意项后再上传。",
                         "缺少中文支持", IsWarn:=True)
                Return
            End If
        End If

        Dim fileName As String = Path.GetFileName(SelectedFile)
        Dim TargetPath As String = $"{Folder}/{fileName}"
        Dim Content As Byte() = File.ReadAllBytes(SelectedFile)
        Dim MaxSize As Long = 41943040
        If Content.LongLength > MaxSize Then
            Hint("文件超过 40 MB，暂时放不下，先压缩一下再传", HintType.Red)
            Return
        End If

        Dim Desc As String = TextDesc.Text.Trim().Replace(vbCrLf, " ").Replace(vbLf, " ")
        Dim Tags As String = TextTags.Text.Trim()
        Dim RawDesc As String = TextDesc.Text.Trim()
        LabLog.Text = "正在上传……"
        RunInNewThread(
            Sub()
                Try
                    '同名文件先查一下，拿到 sha 才能覆盖
                    Dim Sha As String = Nothing
                    Try
                        Dim Old As JObject = JObject.Parse(Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{TargetPath}?ref={StoreBranch}", Nothing))
                        Sha = If(Old("sha")?.ToString, Nothing)
                    Catch
                        Sha = Nothing
                    End Try

                    Dim Msg As String = $"上传 {Name}（{CategoryName(Folder)}）" &
                                        If(Tags = "", "", $"，标签：{Tags}") &
                                        $"，MC：{McVer}，加载器：{Loader}" &
                                        If(Desc = "", "", $"，介绍：{Desc}")
                    Dim Body As New JObject From {
                        {"message", Msg},
                        {"content", Convert.ToBase64String(Content)},
                        {"branch", StoreBranch}
                    }
                    If Sha IsNot Nothing Then Body("sha") = Sha
                    Request("PUT", $"https://api.github.com/repos/{StoreRepo}/contents/{TargetPath}", Body.ToString())
                    '同时写一份信息文件，安装时靠它判断要装到哪个 MC 版本上
                    Try
                        Dim MetaPath As String = $"{Folder}/{fileName}.info.json"
                        Dim MetaSha As String = Nothing
                        Try
                            Dim OldMeta As JObject = JObject.Parse(Request("GET", $"https://api.github.com/repos/{StoreRepo}/contents/{MetaPath}?ref={StoreBranch}", Nothing))
                            MetaSha = If(OldMeta("sha")?.ToString, Nothing)
                        Catch
                            MetaSha = Nothing
                        End Try
                        Dim Meta As New JObject From {
                            {"name", Name},
                            {"desc", TextDesc.Text.Trim()},
                            {"tags", TextTags.Text.Trim()},
                            {"mc", McVer},
                            {"loader", Loader},
                            {"category", Folder},
                            {"file", fileName},
                            {"time", Date.Now.ToString("yyyy-MM-dd HH:mm:ss")}
                        }
                        Dim MetaBody As New JObject From {
                            {"message", $"资源信息：{Name}"},
                            {"content", Convert.ToBase64String(Encoding.UTF8.GetBytes(Meta.ToString()))},
                            {"branch", StoreBranch}
                        }
                        If MetaSha IsNot Nothing Then MetaBody("sha") = MetaSha
                        Request("PUT", $"https://api.github.com/repos/{StoreRepo}/contents/{MetaPath}", MetaBody.ToString())
                    Catch ex As Exception
                        Logger.Warn(ex, "上传资源信息文件失败")
                    End Try
                    RunInUi(Sub()
                                LabLog.Text = $"上传成功：{fileName}" & vbCrLf & "已经出现在下方列表里了。"
                                Hint("上传完成", HintType.Green)
                            End Sub)
                    RefreshList()
                Catch ex As Exception
                    RunInUi(Sub() LabLog.Text = "上传失败：" & ex.Message)
                    Logger.Error(ex, "上传资源失败")
                End Try
            End Sub, "StoreUpload")
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnRefresh.Click
        Hint("正在刷新列表……", Log:=False)
        RunInNewThread(Sub() RefreshList(), "StoreRefresh")
    End Sub

#End Region

End Class
