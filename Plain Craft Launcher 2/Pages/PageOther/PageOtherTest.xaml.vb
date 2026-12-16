Imports System.Security.Principal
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

    Private Sub BtnLuck_Click() Handles BtnLuck.Click
        Jrrp()
    End Sub

    '以下百宝箱功能照搬原版 PCL 实现（仅去掉红色按钮部分）
    Public Shared Sub Jrrp()
        Dim Raw = CInt(Math.Round(Math.Abs((CDbl(($"asdfgbn{Date.Now.DayOfYear}12#3$45{Date.Now.Year}IUY").GetStableHashCode()) / 3 +
                                            CDbl(($"QWERTY{Identify}0*8&6{Date.Now.Day}kjhg").GetStableHashCode()) / 3) / 527) Mod 1001))
        Dim Value = If(Raw < 970, CInt(Math.Round(Raw / 969 * 99)), 100)
        Dim Comment As String
        If Value = 100 Then
            Comment = "！100！100！！！！！" & If(ThemeUnlock(13, ShowDoubleHint:=False), vbCrLf & "隐藏主题 欧皇彩 已解锁！", "")
        ElseIf Value >= 98 Then
            Comment = "！差点就到 100 了呢……"
        ElseIf Value >= 90 Then
            Comment = "！好评如潮！"
        ElseIf Value >= 65 Then
            Comment = "！今天运气不错呢！"
        ElseIf Value > 50 Then
            Comment = "！还行啦，还行啦。"
        ElseIf Value = 50 Then
            Comment = "！五五开……"
        ElseIf Value >= 40 Then
            Comment = "！勉强还行吧……？"
        ElseIf Value >= 20 Then
            Comment = "！呜……"
        ElseIf Value >= 11 Then
            Comment = "？！不会吧……"
        ElseIf Value >= 1 Then
            Comment = "……（是百分制哦）"
        Else
            Comment = "？！"
            If MyMsgBox("在查看结果前，请先同意以下附加使用条款：" & vbCrLf & vbCrLf &
                        "1. 我知晓并了解 PCL 的今日人品功能完全没有出 Bug。" & vbCrLf &
                        "2. PCL 不对使用本软件所间接造成的一切财产损失（如砸电脑等）等负责。",
                        "今日人品 - 附加使用条款", "同意并查看结果", "再见", IsWarn:=True) = 2 Then Return
        End If

        RunInUi(Sub()
                    MyMsgBox(If(FrmMain.IsSystemTimeChanged, "在这个时候，你的人品值会是：", "你今天的人品值是：") & Value & Comment,
                             If(FrmMain.IsSystemTimeChanged, "今日人品? - ", "今日人品 - ") & Date.Now.ToString("yyyy'/'M'/'d"),
                             "我知道了", IsWarn:=Value < 20)
                End Sub)
    End Sub

#End Region

#Region "百宝箱：内存优化"

    Private Shared IsMemoryOptimizeRunning As Boolean = False

    Private Sub BtnMemory_Click() Handles BtnMemory.Click
        RunInThread(Sub() MemoryOptimize(True))
    End Sub

    '照搬原版 PCL 百宝箱：内存优化
    Public Shared Sub MemoryOptimize(ShowHint As Boolean)
        If IsMemoryOptimizeRunning Then
            If ShowHint Then Hint("内存优化尚未结束，请稍等！")
            Return
        End If
        IsMemoryOptimizeRunning = True

        Dim Value As Long
        If WindowsUtils.HasAdminRole() Then
            Dim OldMemory = CDec(My.Computer.Info.AvailablePhysicalMemory)
            Try
                MemoryOptimizeInternal(ShowHint)
            Catch ex As Exception
                Logger.Warn(ex, "内存优化失败", If(ShowHint, LogBehavior.Toast, LogBehavior.ToastIfDebug))
                Return
            Finally
                IsMemoryOptimizeRunning = False
            End Try
            Value = CLng(CDec(My.Computer.Info.AvailablePhysicalMemory) - OldMemory)
        Else
            Logger.Info("没有管理员权限，将以命令行方式进行内存优化")
            Try
                Value = CLng(RunAsAdmin("--memory")) * 1024L
            Catch ex As Exception
                Logger.Warn(ex, "命令行形式内存优化失败")
                If ShowHint Then Hint($"获取管理员权限失败，请尝试右键 PCL，选择 {vbLQ}以管理员身份运行{vbRQ}！", HintType.Red)
                Return
            Finally
                IsMemoryOptimizeRunning = False
            End Try
            If Value < 0 Then Return
        End If

        Dim LeftMemory = StringUtils.FormatByteSize(CLng(My.Computer.Info.AvailablePhysicalMemory))
        Logger.Info($"内存优化完成，可用内存改变量：{StringUtils.FormatByteSize(Value)}，大致剩余内存：{LeftMemory}")
        If Value > 0 Then
            If ShowHint Then Hint($"内存优化完成，可用内存增加了 {StringUtils.FormatByteSize(CLng(Math.Round(Value * 0.8)))}，目前剩余内存 {LeftMemory}！", HintType.Green)
        ElseIf ShowHint Then
            Hint($"内存优化完成，已经优化到了最佳状态，目前剩余内存 {LeftMemory}！")
        End If
    End Sub

    Public Shared Sub MemoryOptimizeInternal(ShowHint As Boolean)
        If Not WindowsUtils.HasAdminRole() Then
            Throw New Exception("内存优化功能需要管理员权限！" & vbCrLf &
                                "如果需要自动以管理员身份启动 PCL，可以右键 PCL，打开 属性 → 兼容性 → 以管理员身份运行此程序。")
        End If

        Logger.Info("获取内存优化权限")
        Using Identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query Or TokenAccessLevels.AdjustPrivileges)
            Dim NewState As New PrivilegeToken With {.PrivilegeCount = 1, .Luid = 0, .Attributes = 2}
            Dim SystemName As String = Nothing
            Dim PrivilegeName As String = "SeProfileSingleProcessPrivilege"
            Dim PreviousState = IntPtr.Zero
            Dim ReturnLength = 0
            If Not LookupPrivilegeValue(SystemName, PrivilegeName, NewState.Luid) OrElse
               Not AdjustTokenPrivileges(Identity.Token, False, NewState, Marshal.SizeOf(NewState), PreviousState, ReturnLength) OrElse
               Marshal.GetLastWin32Error() <> 0 Then
                Throw New Exception($"获取内存优化权限失败（错误代码：{Marshal.GetLastWin32Error()}）")
            End If
        End Using

        If ShowHint Then Hint("正在进行内存优化……")
        For TypeId = 2 To 4
            Logger.Info($"内存优化操作 {TypeId} 开始")
            Dim Handle = GCHandle.Alloc(TypeId, GCHandleType.Pinned)
            Dim Result = CInt(NtSetSystemInformation(80, Handle.AddrOfPinnedObject(), Marshal.SizeOf(TypeId)))
            Handle.Free()
            If Result <> 0 Then Throw New Exception($"内存优化操作 {TypeId} 失败（错误代码：{Result}）")
        Next
    End Sub

    <StructLayout(LayoutKind.Sequential, Pack:=4)>
    Private Structure PrivilegeToken
        Public PrivilegeCount As Integer
        Public Luid As Long
        Public Attributes As Integer
    End Structure

    <DllImport("ntdll.dll", CharSet:=CharSet.Ansi, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function NtSetSystemInformation(SystemInformationClass As Integer, SystemInformation As IntPtr, SystemInformationLength As Integer) As UInteger
    End Function

    <DllImport("advapi32.dll", CharSet:=CharSet.Ansi, EntryPoint:="LookupPrivilegeValueA", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function LookupPrivilegeValue(<MarshalAs(UnmanagedType.VBByRefStr)> ByRef lpSystemName As String,
                                                 <MarshalAs(UnmanagedType.VBByRefStr)> ByRef lpName As String,
                                                 ByRef lpLuid As Long) As Boolean
    End Function

    <DllImport("advapi32.dll", CharSet:=CharSet.Ansi, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function AdjustTokenPrivileges(TokenHandle As IntPtr, DisableAllPrivileges As Boolean,
                                                  ByRef NewState As PrivilegeToken, BufferLength As Integer,
                                                  ByRef PreviousState As IntPtr, ByRef ReturnLength As Integer) As Boolean
    End Function

#End Region

#Region "百宝箱：清理游戏垃圾"

    Private Sub BtnRubbish_Click() Handles BtnRubbish.Click
        RubbishClear()
    End Sub

    '照搬原版 PCL 百宝箱：清理游戏垃圾
    Public Shared Sub RubbishClear()
        RunInUi(Sub()
                    If FrmOtherTest IsNot Nothing AndAlso FrmOtherTest.BtnRubbish IsNot Nothing AndAlso FrmOtherTest.BtnRubbish.IsLoaded Then
                        FrmOtherTest.BtnRubbish.IsEnabled = False
                    End If
                End Sub)
        RunInNewThread(Sub()
                           Try
                               If ModWatcher.HasRunningMinecraft OrElse McLaunchLoader.State = LoadState.Loading Then
                                   Hint("请先关闭所有运行中的游戏！")
                                   Return
                               End If
                               If HasDownloadingTask() Then
                                   Hint("请在所有下载任务完成后再来清理吧！")
                                   Return
                               End If

                               If Not McFolderList.Any Then McFolderListLoader.Start()
                               If PathTemp = Path.GetTempPath() & "PCL\" Then
                                   If Settings.Get(Of Integer)("HintClearRubbish") <= 2 Then
                                       If MyMsgBox("即将清理游戏日志、错误报告、缓存等文件。" & vbCrLf &
                                                   "虽然应该没人往这些地方放重要文件，但还是问一下，是否确认继续？" & vbCrLf & vbCrLf &
                                                   "在完成清理后，需要重启 PCL。", "清理确认", "确定", "取消") = 2 Then Return
                                       Settings.Set("HintClearRubbish", Settings.Get(Of Integer)("HintClearRubbish") + 1)
                                   End If
                               Else
                                   If MyMsgBox("即将清理游戏日志、错误报告、缓存等文件。" & vbCrLf & vbCrLf &
                                               "你已将缓存文件夹手动修改为：" & PathTemp & vbCrLf &
                                               "清理过程中，将删除该文件夹中的所有内容，且无法恢复。请确认其中没有除了 PCL 缓存以外的重要文件！" & vbCrLf & vbCrLf &
                                               "在完成清理后，需要重启 PCL。", "清理确认", "确定", "取消") = 2 Then Return
                               End If

                               Dim Folders As New List(Of String)
                               If Not McFolderList.Any Then McFolderListLoader.WaitForExit()
                               For Each Folder In McFolderList
                                   Folders.Add(Folder.Location)
                                   If Directory.Exists(Folder.Location & "versions") Then
                                       Folders.AddRange(Directory.GetDirectories(Folder.Location & "versions"))
                                   End If
                               Next

                               Dim DeleteFolder As Action(Of String) =
                                   Sub(DirPath As String)
                                       Try
                                           If Directory.Exists(DirPath) Then Directory.Delete(DirPath, True)
                                       Catch ex As Exception
                                           Logger.Warn(ex, $"清理文件夹失败（{DirPath}）")
                                       End Try
                                   End Sub

                               For Each Folder In Folders
                                   DeleteFolder(Path.Combine(Folder, ".mixin.out"))
                                   DeleteFolder(Path.Combine(Folder, "crash-reports"))
                                   DeleteFolder(Path.Combine(Folder, "debug"))
                                   DeleteFolder(Path.Combine(Folder, "logs"))
                                   If Directory.Exists(Folder) Then
                                       For Each FilePath In Directory.GetFiles(Folder)
                                           Dim Name = Path.GetFileName(FilePath)
                                           If Name.StartsWith("hs_err_pid") OrElse Name.EndsWith(".log") OrElse Name = "WailaErrorOutput.txt" Then
                                               Try
                                                   System.IO.File.Delete(FilePath)
                                               Catch ex As Exception
                                                   Logger.Warn(ex, $"清理文件失败（{FilePath}）")
                                               End Try
                                           End If
                                       Next
                                       For Each SubFolder In Directory.GetDirectories(Folder)
                                           Dim Name = Path.GetFileName(SubFolder)
                                           If Name = Path.GetFileName(Folder) & "-natives" OrElse Name = "natives-windows-x86_64" Then
                                               DeleteFolder(SubFolder)
                                           End If
                                       Next
                                   End If
                               Next

                               DeleteFolder(PathTemp)
                               DeleteFolder(OsDrive & "ProgramData\PCL\")
                               MyMsgBox("垃圾已经清理好啦！", "清理完成", "重启 PCL", HighLight:=True, ForceWait:=True)
                               StartProcess(New ProcessStartInfo(PathExe, "--wait"))
                               FormMain.EndProgramForce()
                           Catch ex As Exception
                               Logger.Error(ex, "清理垃圾失败", LogBehavior.Toast)
                           Finally
                               RunInUiWait(Sub()
                                               If FrmOtherTest IsNot Nothing AndAlso FrmOtherTest.BtnRubbish IsNot Nothing AndAlso FrmOtherTest.BtnRubbish.IsLoaded Then
                                                   FrmOtherTest.BtnRubbish.IsEnabled = True
                                               End If
                                           End Sub)
                           End Try
                       End Sub, "Rubbish Clear")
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


