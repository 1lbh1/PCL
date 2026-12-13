''' <summary>
''' 守护进程支持：PCL 被非正常结束时（崩溃、被结束进程、被病毒干掉），由外部小程序 PCLRevWatcher.exe 自动重新拉起；
''' 用户主动点关闭时先通知它退出，不会重启。
''' </summary>
Public Module ModRevWatch

    Private RevWatchProcess As Process = Nothing
    Private RevWatchSignal As Threading.EventWaitHandle = Nothing
    ''' <summary>
    ''' 当前是否处于用户主动关闭流程。
    ''' </summary>
    Public RevWatchStopping As Boolean = False

    ''' <summary>
    ''' 启动守护进程。每个 PCL 进程只会启动一次。
    ''' </summary>
    Public Sub RevWatchStart()
        If RevWatchProcess IsNot Nothing Then Return
        Try
            Dim BaseDir As String = IO.Path.GetDirectoryName(PathExe)
            Dim WatcherPath As String = IO.Path.Combine(BaseDir, "PCLRevWatcher.exe")
            '从内嵌资源释放守护进程，保证更新后也能用
            Try
                Dim ResStream As IO.Stream = Windows.Application.GetResourceStream(New Uri("pack://application:,,,/Resources/PCLRevWatcher.bin")).Stream
                If ResStream IsNot Nothing Then
                    If Not IO.File.Exists(WatcherPath) OrElse New IO.FileInfo(WatcherPath).Length <> ResStream.Length Then
                        Using Fs As New IO.FileStream(WatcherPath, IO.FileMode.Create, IO.FileAccess.Write)
                            ResStream.CopyTo(Fs)
                        End Using
                        Logger.Info("已释放守护进程到程序目录")
                    End If
                    ResStream.Dispose()
                End If
            Catch ex As Exception
                Logger.Warn(ex, "释放内嵌守护进程失败")
            End Try
            If Not IO.File.Exists(WatcherPath) Then
                Logger.Info("未找到守护进程 PCLRevWatcher.exe，本次不启用守护")
                Return
            End If
            Dim Pid As Integer = Process.GetCurrentProcess().Id
            Dim EventName As String = "PCLRevWatch-" & Pid
            RevWatchSignal = New Threading.EventWaitHandle(False, Threading.EventResetMode.ManualReset, EventName)
            Dim Info As New ProcessStartInfo With {
                .FileName = WatcherPath,
                .Arguments = $"{Pid} ""{PathExe}"" ""{EventName}"" 0",
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .WindowStyle = ProcessWindowStyle.Hidden,
                .WorkingDirectory = BaseDir
            }
            RevWatchProcess = Process.Start(Info)
            Logger.Info($"已启动守护进程，PID：{RevWatchProcess.Id}")
        Catch ex As Exception
            Logger.Warn(ex, "启动守护进程失败")
        End Try
    End Sub

    ''' <summary>
    ''' 通知守护进程：这是主动关闭，不要重启。
    ''' </summary>
    Public Sub RevWatchStop()
        RevWatchStopping = True
        Try
            If RevWatchSignal IsNot Nothing Then RevWatchSignal.Set()
        Catch ex As Exception
            Logger.Warn(ex, "通知守护进程失败")
        End Try
        Try
            If RevWatchProcess IsNot Nothing AndAlso Not RevWatchProcess.HasExited Then
                If Not RevWatchProcess.WaitForExit(500) Then RevWatchProcess.Kill()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "结束守护进程失败")
        End Try
        RevWatchProcess = Nothing
    End Sub

End Module
