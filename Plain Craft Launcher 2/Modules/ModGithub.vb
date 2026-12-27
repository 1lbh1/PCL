Imports System.Net
Imports PCL

''' <summary>
''' GitHub 访问加速：把 GitHub 链接自动换成可用的镜像，或按设置直连。
''' </summary>
Public Module ModGithub

    ''' <summary>
    ''' 内置镜像前缀（直接把完整原始链接拼在后面即可）。
    ''' </summary>
    Private ReadOnly MirrorList As String() = {
        "https://gh-proxy.com/",
        "https://ghproxy.net/"
    }

    Private ReadOnly MirrorNames As String() = {"gh-proxy.com", "ghproxy.net"}

    ''' <summary>
    ''' 用于测速的小文件。
    ''' </summary>
    Private Const SpeedTestTarget As String = "https://raw.githubusercontent.com/Hex-Dragon/PCL2/main/LICENCE"

    ''' <summary>
    ''' 当前 GitHub 加速设置：0 自动，1 关闭，2~6 指定镜像。
    ''' </summary>
    Public ReadOnly Property GithubMirrorMode As Integer
        Get
            Try
                Return Settings.Get(Of Integer)("ToolGithubMirror")
            Catch
                Return 0
            End Try
        End Get
    End Property

    Private _FastestMirror As String = Nothing
    Private _FastestTested As Date = Nothing
    ''' <summary>
    ''' 自动模式下测速得出的最快镜像前缀，若都不通则为空串。
    ''' </summary>
    Public ReadOnly Property FastestMirror As String
        Get
            If _FastestMirror IsNot Nothing AndAlso (Date.Now - _FastestTested).TotalMinutes < 10 Then Return _FastestMirror
            Dim Best As String = ""
            Dim BestMs As Long = Long.MaxValue
            For Each Prefix As String In MirrorList
                Dim Ms As Long = TestMirror(Prefix)
                If Ms > 0 AndAlso Ms < BestMs Then
                    BestMs = Ms
                    Best = Prefix
                End If
            Next
            _FastestMirror = Best
            _FastestTested = Date.Now
            Logger.Info($"GitHub 镜像测速完成，最快：{If(Best = "", "无可用镜像", Best)}")
            Return Best
        End Get
    End Property

    ''' <summary>
    ''' 测试单个镜像的响应耗时（毫秒），不可用返回 0。
    ''' </summary>
    Public Function TestMirror(Prefix As String) As Long
        Try
            Dim Req As HttpWebRequest = CType(WebRequest.Create(Prefix & SpeedTestTarget), HttpWebRequest)
            Req.Method = "HEAD"
            Req.Timeout = 4000
            Req.ReadWriteTimeout = 4000
            Req.UserAgent = "PCL-Beta"
            Dim Watch As Stopwatch = Stopwatch.StartNew()
            Using Resp As HttpWebResponse = CType(Req.GetResponse(), HttpWebResponse)
                Watch.Stop()
                If Resp.StatusCode = HttpStatusCode.OK Then Return Math.Max(Watch.ElapsedMilliseconds, 1)
            End Using
        Catch
        End Try
        Return 0
    End Function

    ''' <summary>
    ''' 对所有内置镜像测速，返回按速度排序的结果描述。
    ''' </summary>
    Public Function TestAllMirrors() As String
        Dim Result As New List(Of String)
        Dim Times As New List(Of KeyValuePair(Of String, Long))
        For i As Integer = 0 To MirrorList.Length - 1
            Dim Ms As Long = TestMirror(MirrorList(i))
            Times.Add(New KeyValuePair(Of String, Long)(MirrorNames(i), Ms))
            Logger.Info($"GitHub 镜像 {MirrorNames(i)} 测速：{If(Ms = 0, "不可用", Ms & " ms")}")
        Next
        For Each Item In Times.OrderBy(Function(t) If(t.Value = 0, Long.MaxValue, t.Value))
            Result.Add($"{Item.Key}：{If(Item.Value = 0, "不可用", Item.Value & " ms")}")
        Next
        Return Result.Join(vbCrLf)
    End Function

    ''' <summary>
    ''' 按设置给出镜像前缀列表（不含直连）。
    ''' </summary>
    Public Function GetMirrorPrefixes() As List(Of String)
        Select Case GithubMirrorMode
            Case 1 '关闭
                Return New List(Of String)
            Case 2 To 3 '指定镜像
                Dim Index As Integer = GithubMirrorMode - 2
                If Index >= 0 AndAlso Index < MirrorList.Length Then Return New List(Of String) From {MirrorList(Index)}
                Return New List(Of String)
            Case Else '自动
                Dim Result As New List(Of String)
                Dim Fast As String = FastestMirror
                If Fast <> "" Then Result.Add(Fast)
                For Each Prefix In MirrorList
                    If Prefix <> Fast Then Result.Add(Prefix)
                Next
                Return Result
        End Select
    End Function

    ''' <summary>
    ''' 把 GitHub 链接扩展成需要依次尝试的地址列表。
    ''' </summary>
    Public Function GetUrlCandidates(Url As String) As List(Of String)
        Dim Result As New List(Of String)
        If String.IsNullOrWhiteSpace(Url) Then Return Result
        Dim IsGithub As Boolean = Url.ContainsIgnoreCase("github.com") OrElse Url.ContainsIgnoreCase("githubusercontent.com")
        If Not IsGithub Then
            Result.Add(Url)
            Return Result
        End If
        Dim Prefixes As List(Of String) = GetMirrorPrefixes()
        If GithubMirrorMode = 1 Then '关闭加速，直连
            Result.Add(Url)
            Return Result
        End If
        If GithubMirrorMode = 0 Then Result.Add(Url) '自动：先试直连
        For Each Prefix In Prefixes
            Result.Add(Prefix & Url)
        Next
        If GithubMirrorMode <> 0 Then Result.Add(Url) '指定镜像：最后再试直连
        Return Result.Distinct.ToList
    End Function

    ''' <summary>
    ''' 保证使用 TLS 1.2 及以上，避免部分机器握手失败。
    ''' </summary>
    Private Sub EnsureTls()
        Try
            ServicePointManager.SecurityProtocol = CType(3072 Or 768 Or 192, SecurityProtocolType) 'TLS1.2 | TLS1.1 | TLS1.0
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' 带镜像重试地下载文件。全部失败时抛出异常。
    ''' </summary>
    Public Sub DownloadFile(Url As String, SavePath As String, Optional UserAgent As String = "PCL-Beta")
        EnsureTls()
        Dim Errors As New List(Of String)
        For Each Candidate As String In GetUrlCandidates(Url)
            Try
                Using Wc As New Net.WebClient()
                    Wc.Headers.Add("User-Agent", UserAgent)
                    Wc.DownloadFile(Candidate, SavePath)
                End Using
                If IO.File.Exists(SavePath) AndAlso New IO.FileInfo(SavePath).Length > 0 Then
                    Logger.Info($"已从 {Candidate} 下载文件")
                    Return
                End If
            Catch ex As Exception
                Errors.Add($"{Candidate}：{ex.Message}")
                Try
                    If IO.File.Exists(SavePath) Then IO.File.Delete(SavePath)
                Catch
                End Try
            End Try
        Next
        Throw New Exception("所有下载地址都失败了：" & vbCrLf & Errors.Join(vbCrLf))
    End Sub

    ''' <summary>
    ''' 带镜像重试地下载文本内容。API 地址不走镜像（镜像无法代理 api.github.com）。
    ''' </summary>
    Public Function DownloadString(Url As String, Optional UserAgent As String = "PCL-Beta") As String
        EnsureTls()
        Dim Errors As New List(Of String)
        Dim Candidates As New List(Of String) From {Url}
        If Not Url.ContainsIgnoreCase("api.github.com") AndAlso Not Url.ContainsIgnoreCase("api.kkgithub.com") Then
            Candidates.AddRange(GetUrlCandidates(Url))
        End If
        For Each Candidate As String In Candidates.Distinct.ToList
            Try
                Using Wc As New Net.WebClient()
                    Wc.Headers.Add("User-Agent", UserAgent)
                    Wc.Headers.Add("Accept", "application/vnd.github+json")
                    Wc.Encoding = Encoding.UTF8
                    Return Wc.DownloadString(Candidate)
                End Using
            Catch ex As Net.WebException
                Dim Resp As Net.HttpWebResponse = TryCast(ex.Response, Net.HttpWebResponse)
                If Resp IsNot Nothing AndAlso (Resp.StatusCode = Net.HttpStatusCode.NotFound OrElse Resp.StatusCode = Net.HttpStatusCode.Forbidden) Then
                    Throw '资源不存在 / 被拒绝：交给调用方判断，不再徒劳重试
                End If
                Errors.Add($"{Candidate}：{ex.Message}")
            Catch ex As Exception
                Errors.Add($"{Candidate}：{ex.Message}")
            End Try
        Next
        Throw New Exception("所有地址都访问失败了：" & vbCrLf & Errors.Join(vbCrLf))
    End Function

    ''' <summary>
    ''' 读取仓库最新 Release。没有 Release 时退化为最新的 Tag，全都没有则返回 Nothing。
    ''' 返回的 JObject 中 tag_name 为版本号，asset 可能为空。
    ''' </summary>
    Public Function GetLatestRelease(Repo As String, Optional UserAgent As String = "PCL-Beta") As JObject
        Try
            Return JObject.Parse(DownloadString($"https://api.github.com/repos/{Repo}/releases/latest", UserAgent))
        Catch ex As Net.WebException
            Dim Resp As Net.HttpWebResponse = TryCast(ex.Response, Net.HttpWebResponse)
            If Resp Is Nothing OrElse Resp.StatusCode <> Net.HttpStatusCode.NotFound Then Throw
        End Try
        '没有 Release，看看有没有 Tag
        Try
            Dim Text As String = DownloadString($"https://api.github.com/repos/{Repo}/tags", UserAgent)
            Dim Arr As JArray = TryCast(JArray.Parse(Text), JArray)
            If Arr IsNot Nothing AndAlso Arr.Count > 0 Then
                Dim First As JObject = TryCast(Arr(0), JObject)
                If First IsNot Nothing Then
                    Return New JObject From {
                        {"tag_name", First("name")},
                        {"html_url", $"https://github.com/{Repo}/releases"},
                        {"assets", New JArray()}
                    }
                End If
            End If
        Catch ex As Exception
            Logger.Error(ex, "读取 GitHub 标签失败")
        End Try
        Return Nothing
    End Function

End Module
