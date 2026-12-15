Imports System.Diagnostics
Imports System.IO
Imports System.Net.Http
Imports System.Runtime.InteropServices
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Public Class PageOtherTest

#Region "页面"

    Private Shadows IsLoaded As Boolean = False
    Private _autoFileName As String = ""

    Private Sub PageOtherTest_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded

        '重复加载部分
        PanBack.ScrollToHome()

        '非重复加载部分
        If IsLoaded Then Return
        IsLoaded = True

        '还原上次使用的保存目录
        Dim savedFolder As String = ReadIni(PathExe & "PCL\Setup.ini", "PageOtherTestDownloadFolder", "")
        TextFolder.Text = If(String.IsNullOrWhiteSpace(savedFolder), PathExe.BeforeLast("\") & "Download\", savedFolder)

        '文件名自动填充与按钮可用状态
        AddHandler TextUrl.TextChanged, Sub() RefreshUrlState()
        AddHandler TextFileName.TextChanged,
            Sub()
                If _autoFileName IsNot Nothing AndAlso TextFileName.Text <> _autoFileName Then _autoFileName = Nothing
            End Sub
        RefreshUrlState()

    End Sub

    Private Sub RefreshUrlState()
        BtnDownload.IsEnabled = Not String.IsNullOrWhiteSpace(TextUrl.Text)
        '仅当用户没有手动改过文件名时，才按网址自动填充
        Dim autoName As String = GetFileNameFromUrl(TextUrl.Text)
        If String.IsNullOrWhiteSpace(TextFileName.Text) OrElse TextFileName.Text = _autoFileName Then
            TextFileName.Text = autoName
            _autoFileName = autoName
        End If
    End Sub

    ''' <summary>
    ''' 从网址中取出文件名：https://a.com/a.exe → a.exe；末段为空时退回域名。
    ''' </summary>
    Public Shared Function GetFileNameFromUrl(Url As String) As String
        Try
            Dim raw As String = If(Url, "").Trim()
            If raw = "" Then Return ""
            Dim noQuery As String = raw.Split("?"c)(0).Split("#"c)(0).TrimEnd("/"c)
            Dim lastPart As String = noQuery.AfterLast("/")
            If String.IsNullOrWhiteSpace(lastPart) OrElse lastPart.Contains(":") Then
                lastPart = noQuery.AfterLast("//").Replace("/", "").Replace("\", "")
            End If
            '去掉网址中不合法的文件名字符
            lastPart = Regex.Replace(lastPart, "[\\/:*?""<>|]", "_").Trim()
            If lastPart = "" Then Return ""
            If Not lastPart.Contains(".") Then lastPart &= ".exe"
            Return lastPart
        Catch
            Return ""
        End Try
    End Function

#End Region

#Region "百宝箱：今日人品"

    Private Shared ReadOnly JrrpRandom As New Random()

    Public Shared Sub Jrrp()
        Dim score As Integer = JrrpRandom.Next(0, 101)
        Dim comment As String
        Select Case True
            Case score = 100 : comment = "满分！你今天适合去买彩票，不过记得把奖金分我一半。"
            Case score >= 90 : comment = "人品爆棚，今天的更新一次过，红石一次跑通。"
            Case score >= 75 : comment = "状态不错，开个新存档大概率不会遇到苦力怕贴脸。"
            Case score >= 60 : comment = "平平无奇的一天，挖矿记得带火把。"
            Case score >= 40 : comment = "有点悬，建议今天别开困难模式。"
            Case score >= 20 : comment = "运气欠佳，最好别乱删存档，也别乱装模组。"
            Case score >= 1 : comment = "今天出门记得带伞，进游戏前记得存档。"
            Case Else : comment = "0 分。建议今天只挂机，不动手。"
        End Select
        RunInUi(Sub() MyMsgBox($"今日人品：{score} 分" & vbCrLf & vbCrLf & comment, "今日人品"))
    End Sub

#End Region

#Region "百宝箱：内存优化"

    '参照 PCL 原版思路：先把自身能释放的释放掉，再逐个压缩其它进程的工作集，
    '把物理内存尽量腾出来（这样启动游戏时才有真正意义上“更多可用内存”）。
    <DllImport("psapi.dll")>
    Private Shared Function EmptyWorkingSet(hProcess As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function OpenProcess(dwDesiredAccess As Integer, bInheritHandle As Boolean, dwProcessId As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function CloseHandle(hObject As IntPtr) As Boolean
    End Function

    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function OpenProcessToken(hProcess As IntPtr, desiredAccess As Integer, ByRef tokenHandle As IntPtr) As Boolean
    End Function

    <DllImport("advapi32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function LookupPrivilegeValue(lpSystemName As String, lpName As String, ByRef luid As LUID) As Boolean
    End Function

    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function AdjustTokenPrivileges(tokenHandle As IntPtr, disableAllPrivileges As Boolean,
                                                  ByRef newState As TOKEN_PRIVILEGES, bufferLength As Integer,
                                                  ByRef previousState As TOKEN_PRIVILEGES, ByRef returnLength As Integer) As Boolean
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Private Structure LUID
        Public LowPart As Integer
        Public HighPart As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure LUID_AND_ATTRIBUTES
        Public Luid As LUID
        Public Attributes As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure TOKEN_PRIVILEGES
        Public PrivilegeCount As Integer
        Public Privileges As LUID_AND_ATTRIBUTES
    End Structure

    ''' <summary>不需要管理员也能尝试提权，失败就算了。</summary>
    Private Shared Sub TryEnablePrivilege(Name As String)
        Dim Token As IntPtr = IntPtr.Zero
        Try
            'TOKEN_ADJUST_PRIVILEGES(0x20) | TOKEN_QUERY(0x8)
            If Not OpenProcessToken(Process.GetCurrentProcess().Handle, &H28, Token) Then Return
            Dim Id As New LUID
            If Not LookupPrivilegeValue(Nothing, Name, Id) Then Return
            Dim State As New TOKEN_PRIVILEGES With {.PrivilegeCount = 1}
            State.Privileges.Luid = Id
            State.Privileges.Attributes = 2 'SE_PRIVILEGE_ENABLED
            Dim Previous As New TOKEN_PRIVILEGES
            Dim Returned As Integer = 0
            AdjustTokenPrivileges(Token, False, State, 0, Previous, Returned)
        Catch ex As Exception
            Logger.Warn(ex, $"提权失败：{Name}")
        Finally
            If Token <> IntPtr.Zero Then CloseHandle(Token)
        End Try
    End Sub

    Public Shared Sub MemoryOptimize(ShowHint As Boolean)
        Dim freed As Long = MemoryOptimizeInternal(ShowHint)
        If ShowHint Then
            Hint("内存优化完成，可用内存增加 " & Math.Round(freed / 1024 / 1024, 1) & " MB", HintType.Green)
        End If
    End Sub

    ''' <summary>
    ''' 内存优化：整理自身 + 逐个压缩其它进程工作集，返回可用物理内存的增加量（字节）。
    ''' </summary>
    Public Shared Function MemoryOptimizeInternal(ShowHint As Boolean) As Long
        Dim AvailableBefore As Long = CLng(My.Computer.Info.AvailablePhysicalMemory)
        Dim Self As Process = Process.GetCurrentProcess()

        '1. 先把自己能吐的吐掉
        Try
            GC.Collect()
            GC.WaitForPendingFinalizers()
            GC.Collect()
            EmptyWorkingSet(Self.Handle)
        Catch ex As Exception
            Logger.Warn(ex, "整理自身内存失败")
        End Try

        '2. 压缩其它进程
        TryEnablePrivilege("SeProfileSingleProcessPrivilege")
        TryEnablePrivilege("SeDebugPrivilege")
        Dim SuccessCount As Integer = 0
        Dim SkipCount As Integer = 0
        Dim SelfId As Integer = Self.Id
        Dim ProtectedNames As String() = {"system", "idle", "registry", "memory compression", "csrss", "wininit",
                                          "services", "lsass", "smss", "svchost", "dwm", "audiodg",
                                          "java", "javaw"}
        For Each Item As Process In Process.GetProcesses()
            Try
                Dim Id As Integer = Item.Id
                If Id <= 4 OrElse Id = SelfId Then Continue For
                If ProtectedNames.Contains(Item.ProcessName.ToLower()) Then Continue For
                Dim Handle As IntPtr = OpenProcess(&H400 Or &H100, False, Id) 'PROCESS_QUERY_INFORMATION | PROCESS_SET_QUOTA
                If Handle = IntPtr.Zero Then
                    SkipCount += 1
                Else
                    Try
                        If EmptyWorkingSet(Handle) Then SuccessCount += 1 Else SkipCount += 1
                    Finally
                        CloseHandle(Handle)
                    End Try
                End If
            Catch
                SkipCount += 1
            Finally
                Item.Dispose()
            End Try
        Next

        Thread.Sleep(150) '给系统一点时间把内存还回可用列表
        Dim AvailableAfter As Long = CLng(My.Computer.Info.AvailablePhysicalMemory)
        Dim Freed As Long = Math.Max(0L, AvailableAfter - AvailableBefore)
        Logger.Info($"内存优化：压缩了 {SuccessCount} 个进程，跳过 {SkipCount} 个，可用内存增加 {Math.Round(Freed / 1024 / 1024, 1)} MB")
        Return Freed
    End Function

#End Region

#Region "百宝箱：清理游戏垃圾"

    Public Shared Sub RubbishClear()
        Dim res = RubbishClearInternal()
        Hint("清理完成，删除了 " & res.Item1 & " 个文件，释放约 " & Math.Round(res.Item2 / 1024 / 1024, 1) & " MB 空间", HintType.Green)
    End Sub

    ''' <summary>清理 PCL 临时目录中 24 小时之前的临时与缓存文件，返回 (文件数, 字节数)。</summary>
    Public Shared Function RubbishClearInternal() As Tuple(Of Integer, Long)
        Dim count As Integer = 0
        Dim freed As Long = 0
        Try
            If Directory.Exists(PathTemp) Then
                For Each file In New DirectoryInfo(PathTemp).EnumerateFiles("*", SearchOption.AllDirectories)
                    Try
                        If (Now - file.LastWriteTime).TotalHours < 24 Then Continue For
                        Dim size As Long = file.Length
                        file.Delete()
                        freed += size
                        count += 1
                    Catch
                        '被占用的文件跳过
                    End Try
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "清理游戏垃圾失败")
        End Try
        Return New Tuple(Of Integer, Long)(count, freed)
    End Function

#End Region

#Region "百宝箱：按钮绑定"

    Private Sub BtnLuck_Click() Handles BtnLuck.Click
        Jrrp()
    End Sub

    Private Sub BtnMemory_Click() Handles BtnMemory.Click
        If Not BtnMemory.IsEnabled Then Return
        Hint("正在执行内存优化，请稍候…")
        BtnMemory.IsEnabled = False
        RunInNewThread(
            Sub()
                Dim freed As Long = MemoryOptimizeInternal(False)
                RunInUi(
                    Sub()
                        BtnMemory.IsEnabled = True
                        Hint("内存优化完成，共释放 " & Math.Round(freed / 1024 / 1024, 1) & " MB 内存", HintType.Green)
                    End Sub)
            End Sub, "百宝箱内存优化")
    End Sub

    Private Sub BtnRubbish_Click() Handles BtnRubbish.Click
        If Not BtnRubbish.IsEnabled Then Return
        Hint("正在清理游戏垃圾，请稍候…")
        BtnRubbish.IsEnabled = False
        RunInNewThread(
            Sub()
                Dim res = RubbishClearInternal()
                RunInUi(
                    Sub()
                        BtnRubbish.IsEnabled = True
                        Hint("清理完成，删除 " & res.Item1 & " 个文件，释放 " & Math.Round(res.Item2 / 1024 / 1024, 1) & " MB 空间", HintType.Green)
                    End Sub)
            End Sub, "百宝箱清理垃圾")
    End Sub

#End Region

#Region "百宝箱：下载自定义文件"

    Public Shared Sub StartCustomDownload(Url As String, FileName As String, Optional Folder As String = Nothing)
        If String.IsNullOrWhiteSpace(Url) Then Throw New ArgumentException("下载地址不能为空")
        If Not (Url.StartsWithF("http://", True) OrElse Url.StartsWithF("https://", True)) Then Throw New ArgumentException("下载地址必须以 http:// 或 https:// 开头")
        If String.IsNullOrWhiteSpace(FileName) Then FileName = GetFileNameFromUrl(Url)
        If String.IsNullOrWhiteSpace(FileName) Then FileName = "未知文件"

        Dim saveFolder As String = If(String.IsNullOrWhiteSpace(Folder), PathExe.BeforeLast("\") & "Download\", Folder)
        saveFolder = PathUtils.AddSlashSuffix(saveFolder)
        Directory.CreateDirectory(saveFolder)
        Directory.CreateDirectory(PathTemp)

        '重名时自动加序号，避免覆盖已有文件
        Dim localPath As String = saveFolder & FileName
        Dim i As Integer = 1
        While File.Exists(localPath)
            localPath = saveFolder & FileName.BeforeLast(".") & $" ({i})." & FileName.AfterLast(".")
            i += 1
        End While

        RunInThread(
            Sub()
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Try
                    DownloadMultiThreaded(Url, localPath)
                    watch.Stop()
                    Dim sizeMB As Double = New FileInfo(localPath).Length / 1024 / 1024
                    Dim speed As Double = If(watch.Elapsed.TotalSeconds > 0, sizeMB / watch.Elapsed.TotalSeconds, 0)
                    Hint($"下载完成：{localPath}（{Math.Round(sizeMB, 1)} MB，均速 {Math.Round(speed, 1)} MB/s）", HintType.Green)
                Catch ex As Exception
                    Logger.Warn(ex, $"自定义文件下载失败：{Url}")
                    Hint($"下载失败：{ex.Message}", HintType.Red)
                End Try
            End Sub)
    End Sub

    ''' <summary>
    ''' 优先走客户端分段多线程下载；不支持 Range 或文件太小则回落到 PCL 原引擎。
    ''' 线程数取「设置 → 下载 → 最大线程数」，限速取「速度限制」，-1 为不限速。
    ''' </summary>
    Private Shared Sub DownloadMultiThreaded(Url As String, LocalPath As String)
        Dim totalSize As Long = -1
        Dim supportsRange As Boolean = False
        Using client As New HttpClient()
            client.Timeout = TimeSpan.FromSeconds(30)
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) PCL/2.0")

            '先 HEAD 探测长度与 Range 支持
            Try
                Using req As New HttpRequestMessage(HttpMethod.Head, Url)
                    Using resp As HttpResponseMessage = client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).Result
                        If resp.IsSuccessStatusCode Then
                            totalSize = resp.Content.Headers.ContentLength.GetValueOrDefault(-1)
                            Dim ranges = resp.Headers.AcceptRanges
                            supportsRange = totalSize > 0 AndAlso ranges IsNot Nothing AndAlso
                                            ranges.Any(Function(x) String.Equals(x, "bytes", StringComparison.OrdinalIgnoreCase))
                        End If
                    End Using
                End Using
            Catch ex As Exception
                Logger.Warn(ex, $"HEAD 探测失败，尝试 Range 探测：{Url}")
            End Try

            'HEAD 没给 Accept-Ranges 时，用 bytes=0-0 实测
            If totalSize <= 0 OrElse Not supportsRange Then
                Try
                    Using req As New HttpRequestMessage(HttpMethod.Get, Url)
                        req.Headers.Range = New System.Net.Http.Headers.RangeHeaderValue(0, 0)
                        Using resp As HttpResponseMessage = client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).Result
                            If CInt(resp.StatusCode) = 206 Then
                                Dim cr = resp.Content.Headers.ContentRange
                                If cr IsNot Nothing AndAlso cr.HasLength Then totalSize = cr.Length.Value
                                supportsRange = totalSize > 0
                            End If
                        End Using
                    End Using
                Catch ex As Exception
                    Logger.Warn(ex, $"Range 探测失败：{Url}")
                End Try
            End If

            '太小或不支持分段，交回原引擎（原引擎自己会兜底）
            If totalSize < 2L * 1024 * 1024 OrElse Not supportsRange Then
                Logger.Info($"不支持分段下载或文件过小，回落原引擎：{Url}")
                NetDownloadByLoader(Url, LocalPath)
                Return
            End If

            '线程数：取设置值，但按体积和 512 KB 下限收缩
            Dim threads As Integer = Math.Max(1, Math.Min(64, Settings.Get(Of Integer)("ToolDownloadThread")))
            threads = Math.Min(threads, CInt(Math.Max(1, totalSize \ (512L * 1024))))
            Dim limit As Long = NetTaskSpeedLimitHigh '字节/秒，-1 不限
            Logger.Info($"分段下载：{totalSize / 1024 / 1024} MB，{threads} 线程，限速 {If(limit < 0, "无", (limit / 1024).ToString() & " KB/s")}")

            '预分配文件
            Using fs As New FileStream(LocalPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)
                fs.SetLength(totalSize)
            End Using

            Dim written As Long = 0
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Dim failure As Exception = Nothing

            Dim chunk As Long = totalSize \ threads
            Dim tasks As New List(Of Task)
            For i = 0 To threads - 1
                Dim start As Long = i * chunk
                Dim [end] As Long = If(i = threads - 1, totalSize - 1, (i + 1) * chunk - 1)
                tasks.Add(Task.Run(
                    Sub()
                        Try
                            DownloadRange(client, Url, LocalPath, start, [end], Sub(n)
                                                                            Interlocked.Add(written, n)
                                                                            '限速：整体写入量不得超过「限速 × 已耗时」
                                                                            If limit > 0 Then
                                                                                Dim allowed As Long = CLng(limit * watch.Elapsed.TotalSeconds)
                                                                                Do While Interlocked.Read(written) > allowed + 256 * 1024
                                                                                    Thread.Sleep(40)
                                                                                    allowed = CLng(limit * watch.Elapsed.TotalSeconds)
                                                                                Loop
                                                                            End If
                                                                        End Sub)
                        Catch ex As Exception
                            Interlocked.CompareExchange(Of Exception)(failure, ex, Nothing)
                        End Try
                    End Sub))
            Next
            Try
                Task.WaitAll(tasks.ToArray())
            Catch ex As AggregateException
                failure = ex.Flatten().InnerExceptions.FirstOrDefault()
            End Try

            If failure IsNot Nothing Then
                Logger.Warn(failure, $"分段下载失败，回落原引擎：{Url}")
                FileUtils.Delete(LocalPath)
                NetDownloadByLoader(Url, LocalPath)
                Return
            End If

            If New FileInfo(LocalPath).Length <> totalSize Then
                Logger.Warn($"分段下载后大小不一致（{New FileInfo(LocalPath).Length} ≠ {totalSize}），回落原引擎")
                FileUtils.Delete(LocalPath)
                NetDownloadByLoader(Url, LocalPath)
            End If
        End Using
    End Sub

    ''' <summary>
    ''' 下载 [start, end] 这一段，边读边写到文件的指定偏移，每块回调字节数用于限速与统计。
    ''' </summary>
    Private Shared Sub DownloadRange(client As HttpClient, Url As String, LocalPath As String,
                                    start As Long, [end] As Long, report As Action(Of Long))
        Dim bufferSize As Integer = 128 * 1024
        Dim retry As Integer = 0
Retry:
        Try
            Using req As New HttpRequestMessage(HttpMethod.Get, Url)
                req.Headers.Range = New System.Net.Http.Headers.RangeHeaderValue(start, [end])
                Using resp As HttpResponseMessage = client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).Result
                    If CInt(resp.StatusCode) <> 206 Then Throw New HttpRequestException($"分段请求返回 {CInt(resp.StatusCode)}，不是 206")
                    Using netStream = resp.Content.ReadAsStreamAsync().Result
                        Using fs As New FileStream(LocalPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
                            fs.Seek(start, SeekOrigin.Begin)
                            Dim buf(bufferSize - 1) As Byte
                            Dim got As Integer
                            Do
                                got = netStream.Read(buf, 0, bufferSize)
                                If got <= 0 Then Exit Do
                                fs.Write(buf, 0, got)
                                report(got)
                            Loop
                        End Using
                    End Using
                End Using
            End Using
        Catch ex As Exception
            ex.ThrowIfCanceled()
            If retry < 2 Then
                retry += 1
                Thread.Sleep(200 * retry)
                GoTo Retry
            End If
            Throw
        End Try
    End Sub

    Private Sub BtnDownload_Click() Handles BtnDownload.Click
        Dim url As String = TextUrl.Text.Trim()
        If String.IsNullOrWhiteSpace(url) Then Return
        Dim folder As String = TextFolder.Text.Trim()
        WriteIni(PathExe & "PCL\Setup.ini", "PageOtherTestDownloadFolder", folder)
        Try
            StartCustomDownload(url, TextFileName.Text.Trim(), folder)
            Hint("已开始下载，完成后会有提示", HintType.Blue)
        Catch ex As Exception
            Hint(ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub LabSelectFolder_MouseEnter(sender As Object, e As MouseEventArgs) Handles LabSelectFolder.MouseEnter
        LabSelectFolder.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3")
    End Sub

    Private Sub LabSelectFolder_MouseLeave(sender As Object, e As MouseEventArgs) Handles LabSelectFolder.MouseLeave
        LabSelectFolder.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1")
    End Sub

    Private Sub LabSelectFolder_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles LabSelectFolder.MouseLeftButtonUp
        Dim result As List(Of String) = Dialogs.SelectFolder("选择下载文件的保存位置", False, TextFolder.Text)
        If result.Count = 0 Then Return
        TextFolder.Text = result(0)
    End Sub

    Private Sub BtnOpenFolder_Click() Handles BtnOpenFolder.Click
        Dim folder As String = TextFolder.Text.Trim()
        If folder = "" Then folder = PathExe.BeforeLast("\") & "Download\"
        Directory.CreateDirectory(folder)
        OpenExplorer(folder)
    End Sub

#End Region

#Region "回声洞与随机提示"

    Private Shared ReadOnly Caves As String() = {
        "「为什么我的存档又没了？」——因为你没备份。",
        "「启动器能不能自动帮我打模组？」——能，但打错了你得自己修。",
        "「我只是想装一个优化模组。」——然后你装了四十七个。",
        "「这个整合包为什么只有 300 帧？」——因为你开了光影。",
        "「我的红石为什么不动？」——因为它在你出生之前就坏了。",
        "「服务器怎么又崩了？」——因为有人一次刷了 20 万只鸡。",
        "「我只是改了一行代码。」——然后整个工程都要重写。",
        "「为什么苦力怕总是出现在我背后？」——因为它比你更懂 AI。",
        "「这条指令为什么没反应？」——因为游戏版本又变了。",
        "「我硬盘怎么满了？」——每次启动都留下了一个新的游戏版本。",
        "「为什么模组作者不更新了？」——因为他去玩自己做的游戏了。",
        "「我的显卡能不能跑光影？」——能跑，就是不能玩。",
        "「为什么下载这么慢？」——因为你在用单线程下载 3 GB 的文件。",
        "「为什么我进不去服务器？」——因为没有装那个必须装的模组。",
        "「为什么我的角色在虚空里？」——因为你挖穿了自己的路。",
        "「为什么家具模组总是冲突？」——因为它和别人抢同一个方块 ID。"
    }

    Private Shared ReadOnly Hints As String() = {
        "备份存档的习惯，比任何优化模组都值钱。",
        "装模组一次只装一个，出问题的时候你才知道是谁的锅。",
        "光影很吃显卡，笔记本记得插电。",
        "不要随意删除 versions 文件夹里的东西，除非你想重新下载。",
        "整合包里的配置文件，改之前先复制一份。",
        "服务器强制模组校验能省下 80% 的排查时间。",
        "帧数上限设太高，发热和耗电也会跟着上去。",
        "遇到启动报错，先看日志，比问人快得多。",
        "同一个版本同时开两个客户端，容易把存档写坏。",
        "内存分配不是越大越好，留一点给系统。"
    }

    ''' <summary>
    ''' 随机回声洞留言。
    ''' </summary>
    Public Shared Function GetRandomCave() As String
        Return Caves(New Random().Next(0, Caves.Length))
    End Function

    ''' <summary>
    ''' 随机提示，用于启动界面等位置。
    ''' </summary>
    Public Shared Function GetRandomHint() As String
        Return Hints(New Random().Next(0, Hints.Length))
    End Function

    ''' <summary>
    ''' 随机预设提示，用于预设提示文本。
    ''' </summary>
    Public Shared Function GetRandomPresetHint() As String
        Return GetRandomHint()
    End Function

    '回声洞：点击后先清空，再逐字快速显示
    Private EchoSource As String = ""
    Private EchoIndex As Integer = 0
    Private EchoTimer As System.Windows.Threading.DispatcherTimer = Nothing

    Private Sub TextEchoTip_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles TextEchoTip.MouseLeftButtonUp
        EchoSource = GetRandomCave()
        EchoIndex = 0
        TextEchoTip.Text = ""
        If EchoTimer Is Nothing Then
            EchoTimer = New System.Windows.Threading.DispatcherTimer With {.Interval = New TimeSpan(0, 0, 0, 0, 8)}
            AddHandler EchoTimer.Tick, AddressOf EchoTick
        End If
        EchoTimer.Stop()
        EchoTimer.Start()
    End Sub

    Private Sub EchoTick(sender As Object, e As EventArgs)
        If EchoIndex >= EchoSource.Length Then
            EchoTimer.Stop()
            Return
        End If
        EchoIndex = Math.Min(EchoSource.Length, EchoIndex + 3)
        TextEchoTip.Text = EchoSource.Substring(0, EchoIndex)
    End Sub

#End Region

End Class


