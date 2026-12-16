Imports System.Collections.Concurrent
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' 统一的多线程拉取引擎：列表 JSON、预览图片等所有拉取都走这里。
''' 全局并发线程上限 20；列表至少 2 线程；图片 3 线程；网络差自动加线程，网络好时用最少线程。
''' </summary>
Public Module ResourceFetchEngine

    ''' <summary>全局并发线程上限。</summary>
    Public Const MaxFetchThreads As Integer = 20
    Private ReadOnly Gate As New SemaphoreSlim(MaxFetchThreads, MaxFetchThreads)

    Private ReadOnly FetchClient As New HttpClient(New HttpClientHandler With {
        .AutomaticDecompression = DecompressionMethods.Deflate Or DecompressionMethods.GZip,
        .UseCookies = False
    }) With {.Timeout = TimeSpan.FromSeconds(30)}

    ''' <summary>最近测得的平均拉取速度（字节/秒），用于自适应线程数。</summary>
    Private LastSpeed As Long = 2 * 1024 * 1024L

    ''' <summary>网络差就多起线程，网络好就少起线程；最终不超过全局上限 20。</summary>
    Private Function PickThreads(MinThreads As Integer, Cap As Integer, TotalSize As Long) As Integer
        Dim T As Integer = If(LastSpeed < 300 * 1024L, Cap, If(LastSpeed < 1024 * 1024L, Math.Min(Cap, 8), MinThreads))
        If TotalSize > 0 Then T = Math.Min(T, CInt(Math.Max(1, TotalSize \ (64L * 1024))))
        Return Math.Max(1, Math.Min(MaxFetchThreads, T))
    End Function

    Private Function NewGetRequest(Url As String, Optional RangeStart As Long = -1, Optional RangeEnd As Long = -1) As HttpRequestMessage
        Dim RealUrl As String = SecretCdnSign(Url)
        Dim Req As New HttpRequestMessage(HttpMethod.Get, RealUrl)
        If RangeStart >= 0 Then Req.Headers.Range = New RangeHeaderValue(RangeStart, RangeEnd)
        SecretHeadersSign(RealUrl, Req, True)
        Return Req
    End Function

    Private Sub UpdateSpeed(Bytes As Long, Ms As Long)
        If Ms <= 0 OrElse Bytes <= 0 Then Return
        Dim Speed As Long = Bytes * 1000L \ Ms
        SyncLock Gate
            LastSpeed = (LastSpeed + Speed) \ 2
        End SyncLock
    End Sub

    ''' <summary>
    ''' 多线程拉取指定地址的全部字节。
    ''' 支持 Range 时分段多线程下载；不支持时并发多个请求，谁先成功用谁（至少 MinThreads 个线程）。
    ''' </summary>
    Public Function FetchBytes(Url As String, Optional MinThreads As Integer = 2, Optional Cap As Integer = MaxFetchThreads) As Byte()
        MinThreads = Math.Max(1, Math.Min(MaxFetchThreads, MinThreads))
        Cap = Math.Max(MinThreads, Math.Min(MaxFetchThreads, Cap))

        Dim TotalSize As Long = -1
        Dim SupportsRange As Boolean = False
        ' 先 HEAD 探测大小与是否支持 Range
        Try
            Dim HeadReq As New HttpRequestMessage(HttpMethod.Head, SecretCdnSign(Url))
            SecretHeadersSign(HeadReq.RequestUri.ToString, HeadReq, True)
            Gate.Wait()
            Try
                Using Resp As HttpResponseMessage = FetchClient.SendAsync(HeadReq, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                    If Resp.IsSuccessStatusCode Then
                        TotalSize = Resp.Content.Headers.ContentLength.GetValueOrDefault(-1)
                        Dim Ar = Resp.Headers.AcceptRanges
                        SupportsRange = TotalSize > 0 AndAlso Ar IsNot Nothing AndAlso
                                        Ar.Any(Function(x) String.Equals(x, "bytes", StringComparison.OrdinalIgnoreCase))
                    End If
                End Using
            Finally
                Gate.Release()
            End Try
        Catch ex As Exception
            Logger.Warn(ex, $"多线程拉取：HEAD 探测失败（{Url}）")
        End Try

        ' HEAD 没给 Accept-Ranges 时，用 bytes=0-0 实测
        If TotalSize <= 0 OrElse Not SupportsRange Then
            Try
                Dim ProbeReq As HttpRequestMessage = NewGetRequest(Url, 0, 0)
                Gate.Wait()
                Try
                    Using Resp As HttpResponseMessage = FetchClient.SendAsync(ProbeReq, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                        If CInt(Resp.StatusCode) = 206 Then
                            Dim Cr = Resp.Content.Headers.ContentRange
                            If Cr IsNot Nothing AndAlso Cr.HasLength Then TotalSize = Cr.Length.Value
                            SupportsRange = TotalSize > 0
                        End If
                    End Using
                Finally
                    Gate.Release()
                End Try
            Catch ex As Exception
                Logger.Warn(ex, $"多线程拉取：Range 探测失败（{Url}）")
            End Try
        End If

        ' 支持 Range 且不是太小：分段多线程下载
        If SupportsRange AndAlso TotalSize >= 64L * 1024 Then
            Dim Threads As Integer = PickThreads(MinThreads, Cap, TotalSize)
            Dim Buffer(TotalSize - 1) As Byte
            Dim Chunk As Long = TotalSize \ Threads
            Dim Tasks As New List(Of Task)
            Dim Failure As Exception = Nothing
            Dim Watch As Stopwatch = Stopwatch.StartNew()
            For i = 0 To Threads - 1
                Dim Start As Long = i * Chunk
                Dim [End] As Long = If(i = Threads - 1, TotalSize - 1, (i + 1) * Chunk - 1)
                Tasks.Add(Task.Run(
                    Sub()
                        Gate.Wait()
                        Try
                            Dim Req As HttpRequestMessage = NewGetRequest(Url, Start, [End])
                            Using Resp As HttpResponseMessage = FetchClient.SendAsync(Req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                                If Not Resp.IsSuccessStatusCode Then Throw New Exception($"HTTP {CInt(Resp.StatusCode)}")
                                Using Stream = Resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                                    Dim Pos As Long = Start
                                    Dim TempBuf(8191) As Byte
                                    Do While Pos <= [End]
                                        Dim Want As Integer = CInt(Math.Min(CLng(TempBuf.Length), [End] - Pos + 1))
                                        Dim N As Integer = Stream.Read(TempBuf, 0, Want)
                                        If N <= 0 Then Exit Do
                                        Array.Copy(TempBuf, 0, Buffer, Pos, N)
                                        Pos += N
                                    Loop
                                    If Pos <= [End] Then Throw New Exception("下载的数据不完整")
                                End Using
                            End Using
                        Catch ex As Exception
                            Interlocked.CompareExchange(Of Exception)(Failure, ex, Nothing)
                        Finally
                            Gate.Release()
                        End Try
                    End Sub))
            Next
            Try
                Task.WaitAll(Tasks.ToArray())
            Catch ex As AggregateException
                If Failure Is Nothing Then Failure = ex.Flatten().InnerExceptions.FirstOrDefault()
            End Try
            If Failure IsNot Nothing Then Throw Failure
            UpdateSpeed(TotalSize, Watch.ElapsedMilliseconds)
            Logger.Info($"多线程拉取完成：{Url}（{TotalSize} 字节，{Threads} 线程）")
            Return Buffer
        End If

        ' 小文件或不支持 Range：并发多个请求，谁先成功用谁（线程数不少于 MinThreads）
        Dim RaceThreads As Integer = Math.Max(MinThreads, If(LastSpeed < 300 * 1024L, Cap, MinThreads))
        RaceThreads = Math.Max(1, Math.Min(MaxFetchThreads, RaceThreads))
        Dim Result As Byte() = Nothing
        Dim LastEx As Exception = Nothing
        Dim Done As New ManualResetEventSlim(False)
        Dim Pending As Integer = RaceThreads
        Dim Watch2 As Stopwatch = Stopwatch.StartNew()
        For i = 0 To RaceThreads - 1
            Dim DelayMs As Integer = i * 300
            Task.Run(
                Sub()
                    Try
                        If DelayMs > 0 Then Thread.Sleep(DelayMs)
                        If Done.IsSet Then Return
                        Gate.Wait()
                        Try
                            If Done.IsSet Then Return
                            Dim Req As HttpRequestMessage = NewGetRequest(Url)
                            Using Resp As HttpResponseMessage = FetchClient.SendAsync(Req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                                If Not Resp.IsSuccessStatusCode Then Throw New Exception($"HTTP {CInt(Resp.StatusCode)}")
                                Dim Bytes As Byte() = Resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
                                If Interlocked.CompareExchange(Of Byte())(Result, Bytes, Nothing) Is Nothing Then Done.Set()
                            End Using
                        Finally
                            Gate.Release()
                        End Try
                    Catch ex As Exception
                        Interlocked.CompareExchange(Of Exception)(LastEx, ex, Nothing)
                    Finally
                        If Interlocked.Decrement(Pending) = 0 Then Done.Set()
                    End Try
                End Sub)
        Next
        Done.Wait()
        If Result Is Nothing Then Throw If(LastEx, New Exception("拉取失败：" & Url))
        UpdateSpeed(Result.Length, Watch2.ElapsedMilliseconds)
        Return Result
    End Function

    ''' <summary>拉取文本（列表 JSON 等），至少 2 线程。</summary>
    Public Function FetchString(Url As String, Optional MinThreads As Integer = 2, Optional Cap As Integer = MaxFetchThreads) As String
        Return Encoding.UTF8.GetString(FetchBytes(Url, MinThreads, Cap)).TrimStart(ChrW(&HFEFF))
    End Function

    ''' <summary>与 MyImage 一致的网络图片缓存路径（存在 PCL 临时文件夹里，由系统清理）。</summary>
    Public Function ImageCachePath(Url As String) As String
        Return $"{PathTemp}MyImage\{Url.GetStableHashCode()}.png"
    End Function

    ''' <summary>
    ''' 多线程拉取图片并写入指定文件（依次尝试备选地址）。
    ''' </summary>
    Public Sub FetchImageToFile(Urls As IEnumerable(Of String), LocalPath As String, Optional Threads As Integer = 1)
        Dim LastEx As Exception = Nothing
        For Each U In Urls
            If String.IsNullOrEmpty(U) OrElse Not U.StartsWithF("http", True) Then Continue For
            Try
                Dim Bytes As Byte() = FetchBytes(U, Threads, MaxFetchThreads)
                Directory.CreateDirectory(Path.GetDirectoryName(LocalPath))
                Dim TmpPath As String = LocalPath & ".tmp" & GetUuid()
                File.WriteAllBytes(TmpPath, Bytes)
                Try
                    If File.Exists(LocalPath) Then File.Delete(LocalPath)
                Catch
                End Try
                File.Move(TmpPath, LocalPath)
                Return
            Catch ex As Exception
                LastEx = ex
            End Try
        Next
        Throw If(LastEx, New Exception("图片拉取失败"))
    End Sub

    ''' <summary>用固定的 3 个线程并发把多张图片拉进缓存（只写缓存，不显示）。</summary>
    Public Sub PrefetchImagesToCache(Urls As IEnumerable(Of String))
        Dim Queue As New ConcurrentQueue(Of String)(Urls.Distinct())
        Dim Workers As New List(Of Task)
        For i = 1 To 3
            Workers.Add(Task.Run(
                Sub()
                    Dim U As String
                    Do While Queue.TryDequeue(U)
                        Try
                            Dim CachePath As String = ImageCachePath(U)
                            If File.Exists(CachePath) Then Continue Do
                            FetchImageToFile({U, DlSourceModGet(U)}, CachePath, 3)
                        Catch ex As Exception
                            Logger.Warn(ex, $"预拉取图片失败：{U}")
                        End Try
                    Loop
                End Sub))
        Next
        Try
            Task.WaitAll(Workers.ToArray())
        Catch
        End Try
    End Sub

#Region "页面缓存管理"

    ''' <summary>最多保留的页面缓存数（第 1 页永久保留）。</summary>
    Public Const MaxCachedPages As Integer = 4
    Private ReadOnly PageCacheLock As New Object
    Private ReadOnly CachedPages As New List(Of Integer)
    Private ReadOnly PageLogoUrls As New Dictionary(Of Integer, List(Of String))

    ''' <summary>
    ''' 记录一页的图片缓存；超过 4 页时淘汰最久没用的页（绝不淘汰第 1 页）对应的图片缓存文件。
    ''' </summary>
    Public Sub TouchPageCache(Page As Integer, LogoUrls As IEnumerable(Of String))
        SyncLock PageCacheLock
            CachedPages.Remove(Page)
            CachedPages.Add(Page)
            PageLogoUrls(Page) = LogoUrls.ToList()
            While CachedPages.Count > MaxCachedPages
                Dim Victim As Integer = Integer.MinValue
                For Each P In CachedPages
                    If P <> 0 Then
                        Victim = P
                        Exit For
                    End If
                Next
                If Victim = Integer.MinValue Then Exit While
                CachedPages.Remove(Victim)
                Dim Urls As List(Of String) = Nothing
                If PageLogoUrls.TryGetValue(Victim, Urls) Then
                    For Each U In Urls
                        Try
                            Dim P As String = ImageCachePath(U)
                            If File.Exists(P) Then File.Delete(P)
                        Catch
                        End Try
                    Next
                    PageLogoUrls.Remove(Victim)
                End If
                Logger.Info($"资源列表缓存：淘汰第 {Victim + 1} 页的图片缓存（最多保留 {MaxCachedPages} 页，第 1 页永久保留）")
            End While
        End SyncLock
    End Sub

#End Region

End Module