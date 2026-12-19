Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Net.Sockets
Imports System.Reflection
Imports PCL

Public Class PageLinkMain
    Private Const INVITE_CODE_VERSION As Integer = 2

    '===============================
    '  状态机与前端页面
    '===============================

#Region "状态管理"

    Public Enum LinkStates
        Waiting
        Loading
        Failed
        Finished
    End Enum
    Public Shared LinkState As LinkStates = LinkStates.Waiting

    ''' <summary>
    ''' 切换到指定的状态。
    ''' </summary>
    Private Sub ChangeState(NewState As LinkStates)
        If LinkState = NewState Then Return
        Dim OldState = LinkState
        LinkState = NewState
        Logger.Info($"主状态由 {OldState} 变更为 {NewState}")
        '触发状态切换
        RunInUi(
        Sub()
            Select Case NewState
                Case LinkStates.Waiting
                    SwitchToWaiting(OldState)
                Case LinkStates.Loading
                    SwitchToLoading(OldState)
                Case LinkStates.Failed
                    SwitchToFailed(OldState)
                Case LinkStates.Finished
                    SwitchToFinished(OldState)
            End Select
        End Sub)
    End Sub

    '让加载器的 成功/失败 事件触发状态切换
    Private Sub LoaderInit() Handles Me.Initialized
        PageLoaderInit(Load, PanLoad, PanContent, PanAlways, LinkLoader, AutoRun:=False)
        AddHandler LinkLoader.OnStateChangedUi,
        Sub(Loader As LoaderBase, NewState As LoadState, OldState As LoadState)
            Select Case NewState
                Case LoadState.Finished
                    ChangeState(LinkStates.Finished)
                Case LoadState.Failed
                    Telemetry("联机失败", "Exception", FilterUserName(Loader.Error.GetDisplay(True), "*"))
                    ChangeState(LinkStates.Failed)
            End Select
        End Sub
    End Sub

    '页面动画兼容
    Private Sub UpdatePanelVisibility() Handles Me.PageEnter
        Dim IsFinished As Boolean = LinkState = LinkStates.Finished
        FrmLinkMain.PanSelect.Visibility = If(LinkState = LinkStates.Waiting, Visibility.Visible, Visibility.Collapsed)
        FrmLinkMain.PanFinish.Visibility = If(IsFinished AndAlso Not RoomPanelShown, Visibility.Visible, Visibility.Collapsed)
        FrmLinkMain.PanRoom.Visibility = If(IsFinished AndAlso RoomPanelShown, Visibility.Visible, Visibility.Collapsed)
    End Sub

#End Region

#Region "初始页面 (Waiting)"

    '由任意状态切换到 Waiting
    Private Sub SwitchToWaiting(OldState As LinkStates)
        '关闭房间面板
        HideRoomPanel()
        '加载器与进程状态
        LinkLoader.Cancel()
        EmptyPeerTicks = 0
        SyncLock LinkLoader.LockState
            LinkLoader.State = LoadState.Waiting
        End SyncLock
        ProcessStop()
        '页面切换
        If OldState <> LinkStates.Finished Then
            '从完成页面退出时，PageOnContentExit 结束会触发 PageEnter 事件，这会调用 UpdatePanelVisibility
            '如果在现在提前调用了，会丢失完成页面的退出动画
            UpdatePanelVisibility()
        End If
        PageOnContentExit()
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '创建
    Private Sub Create_MouseLeftButtonUp() Handles PanSelectCreate.MouseLeftButtonUp
        '检查是否有游戏用户名
        If Not EnsurePlayerName() Then Return
        '输入端口号
        Dim Port As String = MyMsgBoxInput("输入端口", $"在单人游戏的暂停菜单选择 {vbLQ}对局域网开放{vbRQ}，然后输入端口数字。{vbCrLf}甚至可以输入其他游戏的端口……嗯……",
            ValidateRules:=New Collection(Of Validate) From {New ValidateInteger(1024, 65535)},
            HintText:="端口号")
        If Port Is Nothing Then Return
        '基础信息
        IsServerSide = True
        ServerPort = Port
        Dim GenerateRandomCode =
        Function() As String
            Dim Result As String = ""
            For i = 1 To 5
                Result &= RandomInteger(0, 35).ConvertRadix(36)
            Next
            Return Result.Replace("O", "0").Replace("I", "1")
        End Function
        NetworkName = $"P{ServerPort.ConvertRadix(16).PadLeft(4, "0"c)}-{GenerateRandomCode()}"
        NetworkSecret = GenerateRandomCode()
        DiscoverNodeID = -1
        Logger.Info($"尝试创建房间，网络名 {NetworkName}，网络密码 {NetworkSecret}，端口 {ServerPort}")
        '启动
        ChangeState(LinkStates.Loading)
    End Sub

    '加入
    Private Shared LastCode As String = Nothing
    ''' <summary>
    ''' 输入邀请码，切换到联机页并立即加入房间。
    ''' </summary>
    Public Shared Sub Join() Handles PanSelectJoin.MouseLeftButtonUp
        Dim Code As String = MyMsgBoxInput("输入邀请码", "输入房主发给你的邀请码。",
            HintText:=If(String.IsNullOrEmpty(LastCode), "", "使用上一次的邀请码"))
        If Not String.IsNullOrEmpty(LastCode) AndAlso Code IsNot Nothing AndAlso Code = "" Then Code = LastCode
        If Code Is Nothing Then Return
        Join(Code)
    End Sub
    Public Sub JoinInternal(Code As String)
        If Code Is Nothing Then Return
        '检查是否有游戏用户名
        If Not EnsurePlayerName() Then Return
        '基础格式校验
        Dim ValidateResult = ValidateCodeFormat(Code)
        If ValidateResult IsNot Nothing Then
            Hint(ValidateResult, HintType.Red)
            Return
        End If
        Code = FixCodeFormat(Code)
        Logger.Info($"实际使用的邀请码：{Code}")
        '基础信息
        IsServerSide = False
        ServerPort = Code.Substring(1, 4).Upper.ConvertRadix(16, 10)
        NetworkName = Code.Substring(0, 11)
        NetworkSecret = Code.Substring(12, 5)
        If Code.Substring(20, 3) = "000" Then
            DiscoverNodeID = -2
        Else
            DiscoverNodeID = Code.Substring(20, 3).Upper.ConvertRadix(16, 10)
        End If
        Logger.Info($"尝试加入房间，网络名 {NetworkName}，网络密码 {NetworkSecret}，端口 {ServerPort}，发现节点 {DiscoverNodeID}")
        '启动
        LastCode = Code
        ChangeState(LinkStates.Loading)
    End Sub
    Public Shared Function ValidateCodeFormat(Code As String) As String
        If Code Is Nothing Then Return "邀请码为空！"
        Code = FixCodeFormat(Code)
        '判断类型
        If Not (Code.Length >= 14 AndAlso Code(0) = "P"c AndAlso Code(5) = "-"c AndAlso Code(11) = "-"c) Then
            If Code.StartsWithF("U/") Then 'HMCL
                Return "请让房主使用PCL（改版）创建房间！"
            ElseIf Code.Length = 10 Then '社区版
                Return "请让房主使用非社区版的PCL（改版）创建房间！"
            Else
                Return "邀请码有误，请让房主使用PCL（改版）创建房间！"
            End If
        End If
        '校验版本
        If Code.Length >= 23 AndAlso Code(17) = "-"c AndAlso
            Val(Code.Substring(18, 2)) > INVITE_CODE_VERSION Then Return "你的PCL（改版）版本太老了，请在更新PCL（改版）之后再联机！"
        Return Nothing
    End Function
    Private Shared Function FixCodeFormat(Code As String) As String
        Code = Code.Between("【", "】").Between("[", "]") '从完整消息中提取
        Code = Code.Upper.Replace("O", "0").Replace("I", "1") '输入修正
        '版本 1 兼容
        If Code.Length >= 17 AndAlso (Code.Length < 23 OrElse (Code.Length >= 18 AndAlso Code(17) <> "-"c)) Then
            Code = Code.Substring(0, 17) & "-0105E"
        End If
        Return Code
    End Function

    '自动加入

    ''' <summary>
    ''' 切换到联机页并立即加入指定房间。
    ''' </summary>
    Public Shared Sub Join(Code As String)
        If LinkState <> LinkStates.Waiting Then
            Hint("你已经在联机房间中了！", HintType.Red)
        ElseIf FrmMain.PageCurrent = FormMain.PageType.Link Then
            FrmLinkMain.JoinInternal(Code)
        Else
            AutoJoinCode = Code
            FrmMain.PageChange(FormMain.PageType.Link, FormMain.PageSubType.LinkMain)
        End If
    End Sub
    '在进入页面时自动尝试加入房间
    Private Shared AutoJoinCode As String = Nothing
    Private Sub PanSelectJoin_Loaded() Handles PanSelectJoin.Loaded
        If AutoJoinCode Is Nothing Then Return
        If LinkState = LinkStates.Waiting Then JoinInternal(AutoJoinCode)
        AutoJoinCode = Nothing
    End Sub

#End Region

#Region "加载页面 (Loading | Failed)"

    '由 Waiting 或 Failed 状态切换到 Loading
    Private Sub SwitchToLoading(OldState As LinkStates)
        '清理变量
        Peers = Nothing
        FailCount = 0
        EmptyPeerTicks = 0
        '加载器与进程状态
        LinkLoader.Start(IsForceRestart:=True)
        '页面切换会由 Loader 调用 MyPageRight 来触发
        'UI 更新
        UpdateProgressBar(0)
        LabLoadTitle.Text = If(IsServerSide, "创建房间中", "加入房间中")
        UpdateLoadingPage("正在初始化……", "准备初始化")
    End Sub

    '由 Loading 状态切换到 Failed
    Private Sub SwitchToFailed(OldState As LinkStates)
        '加载器与进程状态
        LinkLoader.Cancel()
        ProcessStop()
        'UI 更新
        UpdateProgressBar(1)
        '显示错误信息
        LabLoadTitle.Text = FailReason
        Dim Brief As String = LinkLoader.Error.GetDisplay(False)
        Dim InnerEx As Exception = LinkLoader.Error
        If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Do Until InnerEx.InnerException Is Nothing
            InnerEx = InnerEx.InnerException
            If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Loop
        LabLoadDesc.Text = If(Brief.StartsWithF("$"), Brief.TrimStart("$"), LinkLoader.Error.GetDisplay(True))
        Logger.Warn(LinkLoader.Error, LabLoadTitle.Text)
    End Sub

    '===============================
    '  页面 UI
    '===============================

    Private Sub UpdateLoadingPage(Title As String, FailBrief As String)
        If FailReason = FailBrief & "失败" Then Return
        FailReason = FailBrief & "失败"
        Logger.Info($"开始步骤：{Title}")
        RunInUiWait(
        Sub()
            If FrmLinkMain Is Nothing OrElse Not FrmLinkMain.LabLoadDesc.IsLoaded Then Return
            FrmLinkMain.LabLoadDesc.Text = Title
        End Sub)
    End Sub
    Private FailReason As String = "准备初始化"

    '取消加载
    Private Sub BtnLoadCancel_Click() Handles BtnLoadCancel.Click
        ChangeState(LinkStates.Waiting)
    End Sub

    '点击重试
    Private Sub CardLoad_MouseLeftButtonUp() Handles CardLoad.MouseLeftButtonUp
        ChangeState(LinkStates.Loading)
    End Sub

    '进度条
    Private Sub UpdateProgressBar(Optional Value As Double = -1)
        If Value = -1 Then Value = LinkLoader.Progress
        Dim DisplayingProgress As Double = ColumnProgressA.Width.Value
        If Math.Round(Value - DisplayingProgress, 3) = 0 Then Return
        If DisplayingProgress <= Value Then
            Dim NewProgress As Double = If(Value = 1, 1, DisplayingProgress +
                (Value - DisplayingProgress) ^ 2 * 0.5)
            AniStart({
                AaGridLengthWidth(ColumnProgressA, NewProgress - ColumnProgressA.Width.Value, 200),
                AaGridLengthWidth(ColumnProgressB, (1 - NewProgress) - ColumnProgressB.Width.Value, 200)
            }, "Link Progress")
        Else
            ColumnProgressA.Width = New GridLength(Value, GridUnitType.Star)
            ColumnProgressB.Width = New GridLength(1 - Value, GridUnitType.Star)
            AniStop("Link Progress")
        End If
    End Sub
    Private Sub CardLoad_SizeChanged() Handles CardLoad.SizeChanged
        RectProgressClip.Rect = New Rect(0, 0, CardLoad.ActualWidth, 12)
    End Sub

#End Region

#Region "完成页面 (Finished)"

    '由 Loading 状态切换到 Finished
    Private Sub SwitchToFinished(OldState As LinkStates)
        '由于只可能从加载器的完成事件触发，不需要管加载器
        UpdatePanelVisibility() '页面的实际切换会由 Loader 调用 MyPageRight 来触发

        'UI 更新
        If IsServerSide Then
            LabFinishTitle.Text = "已创建房间"
            LabFinishDesc.Text = $"把邀请码发给朋友，让大家加入房间吧！{vbCrLf}邀请码：{GetInviteCode()}"
            BtnFinishExit.Text = "关闭"
            BtnFinishPing.ToolTip = "网络延迟"
            BtnFinishCopy.Visibility = Visibility.Visible
            Copy() '立即复制邀请码
            '下边栏
            BtnFinishPort.Visibility = Visibility.Visible
            LabFinishPort.Visibility = Visibility.Visible
            BtnFinishIp.Visibility = Visibility.Collapsed
            LabFinishIp.Visibility = Visibility.Collapsed
            LabFinishPort.Text = ServerPort
        Else
            LabFinishTitle.Text = "已加入房间"
            LabFinishDesc.Text = $"在多人游戏页面的最下方就能找到联机房间！{vbCrLf}注意：使用离线登录时不要手动输入 IP！"
            BtnFinishExit.Text = "离开"
            BtnFinishPing.ToolTip = "与房主的延迟"
            BtnFinishCopy.Visibility = Visibility.Collapsed
            '下边栏
            BtnFinishPort.Visibility = Visibility.Collapsed
            LabFinishPort.Visibility = Visibility.Collapsed
            LabFinishIp.Text = ClientAddress
            BtnFinishIp.Visibility = Visibility.Visible
            LabFinishIp.Visibility = Visibility.Visible
        End If
        ScheduleRoomPanel() '稍等片刻后自动切换到房间面板
        Update() '立即刷新
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '退出
    Private Sub BtnFinishExit_Click() Handles BtnFinishExit.Click
        TryExit(False, False)
    End Sub
    ''' <summary>
    ''' 退出联机。
    ''' 返回是否弹出了警告窗口并且玩家选择了取消。
    ''' </summary>
    Public Function TryExit(Silent As Boolean, Closing As Boolean) As Boolean
        If LinkState = LinkStates.Waiting OrElse LinkState = LinkStates.Failed Then Return False
        If Not Silent Then
            If IsServerSide AndAlso PeopleCount > 1 Then
                If MyMsgBox("你确定要关闭联机房间吗？" & vbCrLf & "所有玩家都需要重新输入邀请码才可加入游戏！", "退出联机", "确定", "取消", IsWarn:=True) = 2 Then Return True
            ElseIf Closing Then
                If MyMsgBox(If(IsServerSide, "你确定要关闭联机房间吗？", "你确定要离开联机房间吗？"), "退出联机", "确定", "取消") = 2 Then Return True
            End If
        End If
        ChangeState(LinkStates.Waiting)
        Return False
    End Function

    '复制邀请码
    Private Sub Copy() Handles BtnFinishCopy.Click
        Dim CodeText As String = $"在PCL（改版）启动器中输入邀请码【{GetInviteCode()}】，即可加入联机房间！"
        ClipboardSet(CodeText, False)
        Settings.Set("LinkLastAutoJoinInviteCode", CodeText)
        Hint("已复制邀请码！", HintType.Green)
    End Sub
    Private Function GetInviteCode() As String
        Return $"{NetworkName}-{NetworkSecret}-{INVITE_CODE_VERSION.ToString.PadLeft(2, "0"c)}{ _
            If(DiscoverNodeID = -1, 0, DiscoverNodeID).ConvertRadix(16).PadLeft(3, "0"c)}"
    End Function

    '复制 IP
    Private Sub BtnFinishIp_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles BtnFinishIp.MouseLeftButtonUp
        ClipboardSet(ClientAddress, False)
        Hint("已复制服务器地址！", HintType.Green)
    End Sub

#End Region

#Region "玩家名检查"

    ''' <summary>
    ''' 当前设置的游戏用户名，若尚未设置则为空串。
    ''' </summary>
    Private Shared ReadOnly Property PlayerName As String
        Get
            Try
                Select Case Settings.Get(Of Integer)("LoginType")
                    Case CInt(McLoginType.Legacy)
                        Return If(Settings.Get(Of String)("LoginLegacyName"), "").BeforeFirst("¨").Trim
                    Case CInt(McLoginType.Nide)
                        If String.IsNullOrEmpty(Settings.Get(Of String)("CacheNideAccess")) Then Return ""
                        Return If(Settings.Get(Of String)("CacheNideName"), "").Trim
                    Case CInt(McLoginType.Auth)
                        If String.IsNullOrEmpty(Settings.Get(Of String)("CacheAuthAccess")) Then Return ""
                        Return If(Settings.Get(Of String)("CacheAuthName"), "").Trim
                    Case CInt(McLoginType.Ms)
                        If String.IsNullOrEmpty(Settings.Get(Of String)("CacheMsV2Access")) Then Return ""
                        Return If(Settings.Get(Of String)("CacheMsV2Name"), "").Trim
                    Case Else
                        Return ""
                End Select
            Catch ex As Exception
                Logger.Warn(ex, "读取游戏用户名失败")
                Return ""
            End Try
        End Get
    End Property

    ''' <summary>
    ''' 联机前检查是否已经起了游戏用户名。
    ''' 没有则给出红色提示并切回启动页，返回 False。
    ''' </summary>
    Private Function EnsurePlayerName() As Boolean
        If Not String.IsNullOrWhiteSpace(PlayerName) Then Return True
        Hint("你还没给自己起名字，没法联机！请先在启动页填写游戏用户名，再回来联机。", HintType.Red)
        RunInUi(
        Sub()
            If FrmMain.PageCurrent <> FormMain.PageType.Launch Then
                FrmMain.PageChange(FormMain.PageType.Launch)
            End If
        End Sub)
        Return False
    End Function

#End Region

#Region "房间面板 (Room)"

    ''' <summary>
    ''' 是否已经切换到房间面板（成员列表 + 房间信息）。
    ''' </summary>
    Private RoomPanelShown As Boolean = False
    ''' <summary>
    ''' 自动切换的令牌，用于在期间退出时取消切换。
    ''' </summary>
    Private RoomSwitchToken As Integer = 0
    ''' <summary>
    ''' 上次构建成员列表时的成员签名，用于避免每秒重建 UI。
    ''' </summary>
    Private RoomLastSign As String = ""

    ''' <summary>
    ''' 联机成功后先短暂展示结果卡片，再自动进入房间面板。
    ''' </summary>
    Private Sub ScheduleRoomPanel()
        RoomSwitchToken += 1
        Dim Token As Integer = RoomSwitchToken
        RunInNewThread(
        Sub()
            Try
                Thread.Sleep(2600)
                RunInUi(
                Sub()
                    If Token <> RoomSwitchToken Then Return
                    If LinkState <> LinkStates.Finished Then Return
                    ShowRoomPanel()
                End Sub)
            Catch ex As Exception
                '程序正在退出时调度器可能已经关闭，忽略即可
                Logger.Warn(ex, "切换到房间面板失败")
            End Try
        End Sub, "Link Room Switch")
    End Sub

    Private Sub ShowRoomPanel()
        If RoomPanelShown Then Return
        RoomPanelShown = True
        PanFinish.Visibility = Visibility.Collapsed
        PanRoom.Visibility = Visibility.Visible
        PanRoom.Opacity = 0
        AniStart(AaOpacity(PanRoom, 1, 240), "Link Room Fade")
        Logger.Info("切换到联机房间面板")
        RefreshRoomPanel()
    End Sub

    Private Sub HideRoomPanel()
        RoomSwitchToken += 1
        RoomPanelShown = False
        RoomLastSign = ""
        RoomRowCache.Clear()
        If PanRoom IsNot Nothing Then
            PanRoom.Visibility = Visibility.Collapsed
            PanRoom.Opacity = 0
        End If
        If PanRoomMembers IsNot Nothing Then PanRoomMembers.Children.Clear()
    End Sub

    '===============================
    '  成员与信息
    '===============================

    Private Class RoomMember
        Public Name As String
        Public Ping As Double
        Public Relay As Boolean
        Public IsSelf As Boolean
        Public IsHost As Boolean
        Public Key As String
    End Class

    Private Class RoomRowUi
        Public Root As Border
        Public AvatarInitial As TextBlock
        Public LabName As TextBlock
        Public LabPing As TextBlock
        Public Dot As Shapes.Ellipse
        Public LabTag As TextBlock
        Public TagBorder As Border
    End Class

    Private ReadOnly RoomRowCache As New Dictionary(Of String, RoomRowUi)

    Private Shared ReadOnly AvatarPalette As Color() = {
        Color.FromRgb(64, 158, 255), Color.FromRgb(82, 196, 152), Color.FromRgb(247, 174, 70), Color.FromRgb(232, 106, 106),
        Color.FromRgb(154, 132, 233), Color.FromRgb(72, 189, 214), Color.FromRgb(236, 128, 176), Color.FromRgb(120, 168, 96)}

    Private Shared Function AvatarColor(Key As String) As Color
        Dim Hash As Integer = 0
        If Key IsNot Nothing Then
            For Each Ch As Char In Key
                Hash = (Hash * 31 + AscW(Ch)) And Integer.MaxValue
            Next
        End If
        Return AvatarPalette(Hash Mod AvatarPalette.Length)
    End Function

    Private Shared Function PingColor(Ping As Double) As Color
        If Ping <= 0 Then Return Color.FromRgb(160, 160, 160)
        If Ping < 60 Then Return Color.FromRgb(43, 182, 115)
        If Ping < 120 Then Return Color.FromRgb(240, 160, 32)
        Return Color.FromRgb(224, 90, 78)
    End Function

    ''' <summary>
    ''' 刷新房间面板的全部内容。每秒由 Update 调用。
    ''' </summary>
    Private Sub RefreshRoomPanel()
        If Not RoomPanelShown OrElse LinkState <> LinkStates.Finished Then Return
        '顶部
        LabRoomTitle.Text = If(IsServerSide, "已创建房间", "已加入房间")
        LabRoomSub.Text = If(IsServerSide, "你是房主，把邀请码发给朋友吧", "你是房客，已连接到房主")
        BtnRoomCopy.Visibility = If(IsServerSide, Visibility.Visible, Visibility.Collapsed)
        '房间信息
        LabInfoType.Text = If(IsServerSide, "房主（服务端）", "房客（客户端）")
        LabInfoCode.Text = If(IsServerSide, GetInviteCode(), "—")
        LabInfoPort.Text = ServerPort.ToString()
        LabInfoAddress.Text = If(IsServerSide, $"10.114.114.114:{ServerPort}", If(ClientAddress, "—"))
        '成员列表
        Dim Members As New List(Of RoomMember)
        Dim SelfName As String = If(IsServerSide, "你（房主）", "你")
        Dim MyName As String = PlayerName
        If Not String.IsNullOrWhiteSpace(MyName) Then
            SelfName = $"{MyName}（{If(IsServerSide, "房主", "你")}）"
        End If
        Members.Add(New RoomMember With {.Name = SelfName, .IsSelf = True, .IsHost = IsServerSide, .Key = "self"})
        If Peers IsNot Nothing Then
            For Each P As Peer In Peers
                If P.Type = Peer.Types.Misc Then Continue For '公共中继节点不算玩家
                Dim ShowName As String = If(String.IsNullOrWhiteSpace(P.Name), "未知玩家", P.Name)
                Dim Dash As Integer = ShowName.IndexOf("-"c)
                If Dash > 0 AndAlso Dash < ShowName.Length - 1 Then
                    ShowName = ShowName.Substring(0, Dash) & " " & ShowName.Substring(Dash + 1)
                End If
                Members.Add(New RoomMember With {
                    .Name = ShowName, .Ping = P.Ping, .Relay = P.Relay,
                    .IsHost = P.Type = Peer.Types.Server, .Key = P.Name})
            Next
        End If
        Members = Members.OrderByDescending(Function(m) m.IsSelf).ThenByDescending(Function(m) m.IsHost).
            ThenBy(Function(m) m.Key, StringComparer.Ordinal).ToList()
        '人数与延迟
        LabInfoPlayers.Text = Members.Count & " 人"
        Dim ValidPing = Members.Where(Function(m) Not m.IsSelf AndAlso m.Ping > 0).Select(Function(m) m.Ping).ToList()
        LabInfoPing.Text = If(ValidPing.Count > 0, $"{ValidPing.Average():0} ms", "计算中")
        Dim Target As Peer = GetTargetPeer()
        LabInfoRelay.Text = If(Target Is Nothing, "连接中……", If(Target.Relay, "社区中继", "直连 P2P"))
        If Members.Count <= 1 Then
            LabRoomState.Text = If(IsServerSide, "还没有其他玩家加入，把邀请码发给朋友吧。", "正在等待其他玩家出现……")
        Else
            LabRoomState.Text = $"房间内共有 {Members.Count} 名成员"
        End If
        '按需重建行，避免每秒闪烁
        Dim Sign As String = Members.Select(Function(m) m.Key).Join("|")
        If Sign <> RoomLastSign Then
            RoomLastSign = Sign
            RebuildRoomRows(Members)
        End If
        UpdateRoomRows(Members)
    End Sub

    Private Sub RebuildRoomRows(Members As List(Of RoomMember))
        PanRoomMembers.Children.Clear()
        RoomRowCache.Clear()
        For Each M As RoomMember In Members
            Dim Row As RoomRowUi = BuildRoomRow(M)
            RoomRowCache(M.Key) = Row
            PanRoomMembers.Children.Add(Row.Root)
        Next
    End Sub

    Private Sub UpdateRoomRows(Members As List(Of RoomMember))
        For Each M As RoomMember In Members
            Dim Row As RoomRowUi = Nothing
            If Not RoomRowCache.TryGetValue(M.Key, Row) OrElse Row Is Nothing Then Continue For
            '名称
            Row.LabName.Text = M.Name
            '延迟
            If M.IsSelf Then
                Row.LabPing.Text = "0 ms"
                Row.Dot.Fill = New SolidColorBrush(Color.FromRgb(43, 182, 115))
            ElseIf M.Ping > 0 Then
                Row.LabPing.Text = If(M.Ping >= 10, $"{M.Ping:0} ms", $"{M.Ping:0.0} ms")
                Row.Dot.Fill = New SolidColorBrush(PingColor(M.Ping))
            Else
                Row.LabPing.Text = "连接中"
                Row.Dot.Fill = New SolidColorBrush(Color.FromRgb(160, 160, 160))
            End If
            '标签
            Dim Tag As String = Nothing
            If M.IsHost AndAlso Not M.IsSelf Then
                Tag = "房主"
            ElseIf M.Relay Then
                Tag = "中继"
            End If
            If Tag Is Nothing Then
                Row.TagBorder.Visibility = Visibility.Collapsed
            Else
                Row.TagBorder.Visibility = Visibility.Visible
                Row.LabTag.Text = Tag
            End If
        Next
    End Sub

    Private Function BuildRoomRow(M As RoomMember) As RoomRowUi
        Dim Row As New RoomRowUi
        '外框
        Dim Root As New Border With {
            .Height = 50, .Margin = New Thickness(0, 0, 0, 6), .CornerRadius = New CornerRadius(9),
            .Padding = New Thickness(10, 0, 12, 0),
            .Background = New SolidColorBrush(Color.FromArgb(16, 0, 0, 0))
        }
        Dim G As New Grid
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(40)})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        G.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        Root.Child = G
        '头像（PCL 内置的方形 Minecraft 头像）
        Dim AvatarGrid As New Grid With {.Width = 34, .Height = 34, .VerticalAlignment = VerticalAlignment.Center, .HorizontalAlignment = HorizontalAlignment.Left}
        Dim Head As New Image With {.Stretch = Stretch.UniformToFill}
        RenderOptions.SetBitmapScalingMode(Head, BitmapScalingMode.NearestNeighbor)
        Head.Source = GetHeadImage(If(M.IsHost, "Steve", "Alex"))
        Head.Clip = New RectangleGeometry With {.Rect = New Rect(0, 0, 34, 34), .RadiusX = 6, .RadiusY = 6}
        AvatarGrid.Children.Add(Head)
        Grid.SetColumn(AvatarGrid, 0)
        G.Children.Add(AvatarGrid)
        '名字与标签
        Dim NameStack As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(6, 0, 8, 0)}
        Dim LabName As New TextBlock With {.FontSize = 13.5, .TextTrimming = TextTrimming.CharacterEllipsis, .Text = M.Name}
        LabName.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1")
        NameStack.Children.Add(LabName)
        Dim TagBorder As New Border With {
            .CornerRadius = New CornerRadius(4), .Padding = New Thickness(5, 0.5, 5, 1.5),
            .HorizontalAlignment = HorizontalAlignment.Left, .Margin = New Thickness(0, 3, 0, 0),
            .Background = New SolidColorBrush(Color.FromArgb(38, 64, 158, 255)), .Visibility = Visibility.Collapsed
        }
        Dim LabTag As New TextBlock With {.FontSize = 10.5, .Text = "房主", .Foreground = New SolidColorBrush(Color.FromRgb(64, 158, 255))}
        TagBorder.Child = LabTag
        NameStack.Children.Add(TagBorder)
        Grid.SetColumn(NameStack, 1)
        G.Children.Add(NameStack)
        '延迟
        Dim PingStack As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
        Dim Dot As New Shapes.Ellipse With {.Width = 7, .Height = 7, .Margin = New Thickness(0, 0.5, 6, 0), .VerticalAlignment = VerticalAlignment.Center,
            .Fill = New SolidColorBrush(Color.FromRgb(160, 160, 160))}
        Dim LabPing As New TextBlock With {.FontSize = 12.5, .MinWidth = 52, .TextAlignment = TextAlignment.Right, .VerticalAlignment = VerticalAlignment.Center}
        LabPing.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray2")
        PingStack.Children.Add(Dot)
        PingStack.Children.Add(LabPing)
        Grid.SetColumn(PingStack, 2)
        G.Children.Add(PingStack)
        '返回
        Row.Root = Root
        Row.LabName = LabName
        Row.LabPing = LabPing
        Row.Dot = Dot
        Row.LabTag = LabTag
        Row.TagBorder = TagBorder
        Return Row
    End Function

    Private Shared ReadOnly HeadImages As New Dictionary(Of String, ImageSource)

    ''' <summary>
    ''' 获取 PCL 内置的方形 Minecraft 头像（从 64×64 皮肤里裁出头部，而不是整张展开图）。
    ''' </summary>
    Private Shared Function GetHeadImage(Name As String) As ImageSource
        SyncLock HeadImages
            Dim Cached As ImageSource = Nothing
            If HeadImages.TryGetValue(Name, Cached) Then Return Cached
            Dim Result As ImageSource = Nothing
            Try
                Dim Skin As New System.Windows.Media.Imaging.BitmapImage()
                Skin.BeginInit()
                Skin.UriSource = New Uri($"pack://application:,,,/Plain Craft Launcher 2;component/Images/Skins/{Name}.png", UriKind.Absolute)
                Skin.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad
                Skin.EndInit()
                Skin.Freeze()
                '头部本体 8×8（皮肤坐标 8,8），再叠上帽子层 8×8（40,8）
                Dim HeadBody As New System.Windows.Media.Imaging.CroppedBitmap(Skin, New Int32Rect(8, 8, 8, 8))
                Dim HeadHat As New System.Windows.Media.Imaging.CroppedBitmap(Skin, New Int32Rect(40, 8, 8, 8))
                Dim Vis As New DrawingVisual()
                Using Dc As DrawingContext = Vis.RenderOpen()
                    Dc.DrawImage(HeadBody, New Rect(0, 0, 8, 8))
                    Dc.DrawImage(HeadHat, New Rect(0, 0, 8, 8))
                End Using
                Dim Bmp As New System.Windows.Media.Imaging.RenderTargetBitmap(8, 8, 96, 96, PixelFormats.Pbgra32)
                Bmp.Render(Vis)
                Bmp.Freeze()
                Result = Bmp
            Catch ex As Exception
                Logger.Warn(ex, $"载入内置头像失败：{Name}")
                Result = Nothing
            End Try
            HeadImages(Name) = Result
            Return Result
        End SyncLock
    End Function

    '===============================
    '  按钮
    '===============================

    '复制邀请码
    Private Sub BtnRoomCopy_Click() Handles BtnRoomCopy.Click
        Copy()
    End Sub

    '创建新房间（右上角）
    Private Sub BtnRoomCreate_Click() Handles BtnRoomCreate.Click
        If MyMsgBox("创建新房间会先关闭当前房间，所有玩家需要重新输入新的邀请码。是否继续？", "创建新房间", "继续", "取消", IsWarn:=True) = 2 Then Return
        ChangeState(LinkStates.Waiting)
        Create_MouseLeftButtonUp()
    End Sub

    '退出房间
    Private Sub BtnRoomLeave_Click() Handles BtnRoomLeave.Click
        TryExit(False, False)
    End Sub

#End Region

    '===============================
    '  后端
    '===============================

    ''' <summary>
    ''' EasyTier 所在的文件夹路径，以 \ 结尾。
    ''' </summary>
    Private PathEasyTier As String = Paths.AppDataThenName & "EasyTier\"
    ''' <summary>
    ''' 当前是服务端还是客户端。
    ''' </summary>
    Private IsServerSide As Boolean
    ''' <summary>
    ''' 服务端映射前的端口号。
    ''' </summary>
    Private ServerPort As Integer
    ''' <summary>
    ''' 客户端映射后的端口号。
    ''' </summary>
    Private ClientPort As Integer
    ''' <summary>
    ''' RPC 端口号。
    ''' </summary>
    Private RPCPort As Integer
    ''' <summary>
    ''' 在客户端映射后的地址。
    ''' 除非已作为客户端启动 EasyTier，否则一直为 Nothing。
    ''' </summary>
    Private ClientAddress As String = Nothing
    ''' <summary>
    ''' 发现节点的 ID。
    ''' 若必须设定自定义节点则为 -2；若等待选择则为 -1；选择回退节点则为 0；否则为对应节点的 ID。
    ''' </summary>
    Private DiscoverNodeID As Integer = -1
    ''' <summary>
    ''' 网络信息。
    ''' </summary>
    Private NetworkName As String, NetworkSecret As String

#Region "加载"

    Private WithEvents LinkLoader As New LoaderCombo(Of Integer)("联机", {
        New LoaderTask(Of Integer, Integer)("获取配置", AddressOf InitConfig) With {.ProgressWeight = 8},
        New LoaderTask(Of Integer, List(Of NetFile))("准备下载联机模块", AddressOf InitPrepareDownload) With {.ProgressWeight = 2},
        New LoaderDownload("下载联机模块", New List(Of NetFile)) With {.ProgressWeight = 40},
        New LoaderTask(Of Integer, Integer)("启动联机模块", AddressOf InitLaunch) With {.ProgressWeight = 50}
    })

    ''' <summary>
    ''' 当前进程是否以管理员身份运行。EasyTier 创建 TUN 虚拟网卡必须要有管理员权限。
    ''' </summary>
    Private Shared Function IsRunAsAdmin() As Boolean
        Try
            Using Identity As Security.Principal.WindowsIdentity = Security.Principal.WindowsIdentity.GetCurrent()
                Return New Security.Principal.WindowsPrincipal(Identity).IsInRole(Security.Principal.WindowsBuiltInRole.Administrator)
            End Using
        Catch
            Return False
        End Try
    End Function

    '1. 获取服务器配置
    Private Sub InitConfig(Task As LoaderTask(Of Integer, Integer))
        UpdateLoadingPage("正在联网获取配置……", "联网获取配置")
        If VersionBranchMain <> "Official" Then
            '开源版无云端配置，此处使用内置配置，不再中断
            Logger.Info("使用内置联机配置")
        End If
        ServerLoader.WaitForExit(LoaderToSyncProgress:=Task)
        If ServerConfig Is Nothing Then Throw New Exception("无法从服务器获取配置")
        '检查是否已禁用联机功能
        Dim DisableReason = ServerConfig("Link")?("DisableReason2")?.ToString
        If Not String.IsNullOrEmpty(DisableReason) Then Throw New Exception("$" & DisableReason) 'TODO: 可能不会显示错误原因？
        If CType(ServerConfig("Link"), JObject).ContainsKey("MinVersionCode") AndAlso
           VersionCode < ServerConfig("Link")("MinVersionCode").ToObject(Of Integer) Then
            Throw New Exception("$你的PCL（改版）版本太老了，请在更新PCL（改版）之后再联机！")
        End If
    End Sub

    '2. 获取需要下载的文件
    Private ServerVersion As Integer
    Private Sub InitPrepareDownload(Task As LoaderTask(Of Integer, List(Of NetFile)))
        '获取 CPU 架构
        UpdateLoadingPage("正在获取 CPU 架构……", "获取 CPU 架构")
        Dim Architecture As String = GetType(String).Assembly.GetName().ProcessorArchitecture
        Select Case Architecture
            Case ProcessorArchitecture.X86
                Architecture = "i686"
            Case ProcessorArchitecture.Amd64
                Architecture = "x86_64"
            Case ProcessorArchitecture.Arm
                Architecture = "arm64"
            Case Else
                Logger.Warn($"CPU 是不支持的 {Architecture} 架构，这可能会导致联机模块无法启动！")
                Architecture = "arm64"
        End Select
        Logger.Info($"CPU 架构：{Architecture}")
        Telemetry("联机开始")
        '检查 EasyTier 版本
        UpdateLoadingPage("正在检查联机模块版本……", "检查联机模块版本")
        If Not (FileUtils.Exists(PathEasyTier & "联机模块 CLI.exe") AndAlso FileUtils.Exists(PathEasyTier & "联机模块.exe") AndAlso
                FileUtils.Exists(PathEasyTier & "Packet.dll")) Then
            Settings.Set("LinkEasyTierVersion", -1)
        End If
        Dim LocalVersion As Integer = Settings.Get(Of Integer)("LinkEasyTierVersion")
        ServerVersion = ServerConfig("Link")("EasyTierVersion")
        Dim RequiredFiles As New List(Of NetFile)
        Logger.Info($"EasyTier 本地版本：{LocalVersion}，需求版本：{ServerVersion}")
        If LocalVersion < ServerVersion Then
            RequiredFiles.Add(New NetFile(
                ServerConfig("Link")("Downloads").Select(Function(UrlEntry) UrlEntry.ToString.Replace("{arch}", Architecture)),
                PathEasyTier & "EasyTier.zip",
                New FileChecker With {.MinSize = 1024 * 1024 * 2}))
        End If
        '开始下载
        UpdateLoadingPage("正在下载联机模块……", "下载联机模块")
        Task.Output = RequiredFiles
    End Sub

    '3. 启动联机模块
    Private Sub InitLaunch(Task As LoaderTask(Of Integer, Integer))
        '解压文件
        UpdateLoadingPage("正在解压联机模块……", "解压联机模块")
        If FileUtils.Exists(PathEasyTier & "EasyTier.zip") Then
            '解压
            Dim ExtractPath As String = RequestTaskTempFolder()
            FileUtils.ExtractToDirectory(PathEasyTier & "EasyTier.zip", ExtractPath)
            '压缩包里通常套一层目录（如 easytier-windows-x86_64），按实际 exe 位置定位
            Dim SourceDir As String = ""
            Dim CoreFiles As String() = IO.Directory.GetFiles(ExtractPath, "easytier-core.exe", IO.SearchOption.AllDirectories)
            If CoreFiles.Length > 0 Then
                SourceDir = IO.Path.GetDirectoryName(CoreFiles(0))
            Else
                Dim SubDirs As String() = IO.Directory.GetDirectories(ExtractPath)
                If SubDirs.Length = 0 Then Throw New Exception("联机模块压缩包解压后为空，无法继续")
                SourceDir = SubDirs(0)
            End If
            DirectoryUtils.Copy(SourceDir, PathEasyTier)
            '重命名
            If FileUtils.Exists(PathEasyTier & "联机模块.exe") Then FileUtils.Delete(PathEasyTier & "联机模块.exe")
            If FileUtils.Exists(PathEasyTier & "联机模块 CLI.exe") Then FileUtils.Delete(PathEasyTier & "联机模块 CLI.exe")
            FileUtils.Move(PathEasyTier & "easytier-core.exe", PathEasyTier & "联机模块.exe")
            FileUtils.Move(PathEasyTier & "easytier-cli.exe", PathEasyTier & "联机模块 CLI.exe")
            '清理
            FileUtils.Delete(PathEasyTier & "EasyTier.zip")
            Settings.Set("LinkEasyTierVersion", ServerVersion)
        End If
        Task.Progress = 0.07
        '联机模块文件夹里的提权启动器由 PCL 自己补全（不在下载的压缩包里）
        EnsureAdminLauncher()
        '获取节点列表
        UpdateLoadingPage("正在获取节点列表……", "获取节点列表")
        Dim RawPeers As List(Of String)
        Dim CustomPeers As String = Settings.Get(Of String)("LinkCustomPeer")
        If String.IsNullOrWhiteSpace(CustomPeers) Then
            If DiscoverNodeID = -2 AndAlso Not IsServerSide Then
                Panic("未填写自定义节点设置", $"$你必须在 {vbLQ}自定义节点{vbRQ} 设置中填写与房主相同的内容，{vbCrLf}才能进入该房间！")
                Return
            End If
            RawPeers = GetTargetPeers()
        Else
            If DiscoverNodeID <> -2 AndAlso Not IsServerSide Then Hint("房主可能没有使用自定义节点设置，请确认你们的自定义节点设置是否一致！")
            RawPeers = CustomPeers.Split("，,".ToCharArray).Select(Function(p) p.Trim).Where(Function(p) Not String.IsNullOrEmpty(p)).ToList()
            Logger.Info($"使用自定义节点：{CustomPeers}")
        End If
        Task.Progress = 0.13
        '获取空闲端口
        UpdateLoadingPage("正在启动联机模块……", "启动联机模块")
        Dim FreePorts = FindFreePorts(8, ServerPort) 'EasyTier 会占用 ListenersPort 起的多个端口，需留足余量
        ClientPort = FreePorts(0)
        RPCPort = FreePorts(1)
        Dim ListenersPort As Integer = FreePorts(2) '它会占用【当前、当前 +1、当前 +2】共三个端口
        '获取启动参数
        Dim Arguments As String = ServerConfig("Link")("Argument")
        Arguments += $" --network-name={NetworkName} --network-secret={NetworkSecret} --listeners {ListenersPort} --rpc-portal {RPCPort} --private-mode true"
        Dim HostName = If(IsServerSide, "Server-", "Client-") & Identify.GetStableHashCode().ConvertRadix(36).TrimStart("-"c).EnsureLength("0", 6)
        If IsServerSide Then
            Arguments += $" -i 10.114.114.114 --hostname={HostName} --tcp-whitelist={ServerPort} --udp-whitelist={ServerPort}"
        Else
            Arguments += $" -d --hostname={HostName} --tcp-whitelist=0 --udp-whitelist=0"
            '端口转发
            ClientAddress = $"localhost:{ClientPort}"
            Arguments += $" --port-forward tcp://[{IPAddress.IPv6Loopback}]:{ClientPort}/10.114.114.114:{ServerPort}"
            Arguments += $" --port-forward udp://[{IPAddress.IPv6Loopback}]:{ClientPort}/10.114.114.114:{ServerPort}"
            Arguments += $" --port-forward tcp://{IPAddress.Loopback}:{ClientPort}/10.114.114.114:{ServerPort}"
            Arguments += $" --port-forward udp://{IPAddress.Loopback}:{ClientPort}/10.114.114.114:{ServerPort}"
        End If
        For Each Peer As String In RawPeers
            Arguments += $" -p=""{Peer}"""
        Next
        If Settings.Get(Of Integer)("LinkLatencyMode") = 1 Then Arguments += " --latency-first"
        '启动进程
        LastPeersUsed = RawPeers
        ProcessStart(Arguments)
        Task.Progress = 0.15
        '等待连接
        Dim TimeoutCounter As Integer = 0
        Do
            Thread.Sleep(500) '为避免还没启动好先跑 CLI 了，先等半秒
            '刷新信息
            CheckCrash()
            RefreshPeerLoader.WaitForExit(IsForceRestart:=True)
            '查找目标节点
            Dim Ping = GetPeerPing()
            If Ping > 0 Then
                Logger.Info($"已与目标建立连接，当前 Ping 为 {Ping:0.0}ms")
                Telemetry("联机成功", "Server", IsServerSide, "NAT", NATType)
                '连接成功，把本次使用的节点从临时黑名单中移除
                SavePeerBlacklist(GetPeerBlacklist().Where(Function(p) Not RawPeers.Contains(p)).ToList())
                Exit Do '退出循环
            End If
            '更新进度
            Dim LastProgress = Task.Progress
            Dim PeerCount As Integer = If(Peers Is Nothing, -1, Peers.Where(Function(p) p.Ping > 0).Count)
            Select Case PeerCount
                Case -1 'CLI 无返回
                    Task.Progress = (Task.Progress + 0.02).Clamp(0.15, 0.25)
                Case 0 'CLI 有返回，但未连接到任何节点
                    UpdateLoadingPage("正在连接到节点……", "连接节点")
                    Task.Progress = (Task.Progress + 0.02).Clamp(If(IsServerSide, 0.5, 0.3), If(IsServerSide, 0.95, 0.5))
                Case Else '已连接到节点，但未连接到房主
                    UpdateLoadingPage("正在连接到房主……", "连接房主")
                    Task.Progress = (Task.Progress + 0.02).Clamp(Math.Min(0.45 + PeerCount * 0.05, 0.65), 0.95)
            End Select
            '超时判定
            If LastProgress <> Task.Progress Then
                TimeoutCounter = 0
            ElseIf TimeoutCounter < 30 * 2 Then
                TimeoutCounter += 1
            Else '进度停滞超过 30s
                Select Case PeerCount
                    Case -1 'CLI 无返回
                        Panic("无法启动联机模块", "近期日志：" & vbCrLf & LogHistory.Join(vbCrLf))
                    Case 0 'CLI 有返回，但未连接到任何节点
                        '把这些连不上的节点拉进临时黑名单，下次换一批
                        SavePeerBlacklist(GetPeerBlacklist().Concat(RawPeers.Skip(1)).ToList())
                        Panic("无法连接到节点", $"请检查你的网络环境是否良好。{vbCrLf}已把这次连不上的节点加入临时黑名单，重试会自动换一批节点。")
                    Case Else '已连接到节点，但未连接到房主
                        Panic("无法连接到房主", $"可能的原因：{vbCrLf}- 你或者房主的网络环境不佳{vbCrLf}- 房主已关闭房间{vbCrLf}- 邀请码输错了")
                End Select
            End If
        Loop Until Task.IsCanceled
        If Task.IsCanceled Then Throw New OperationCanceledException
        '等待连接稳定，最多 5s
        If IsServerSide Then Return
        UpdateLoadingPage("连接优化中……", "优化连接")
        Task.Progress = 0.999
        For i = 1 To 50
            Dim Server = GetTargetPeer()
            If Server IsNot Nothing AndAlso Not Server.Relay AndAlso Server.Ping < 100 Then Return '结束
            If Task.IsCanceled Then Throw New OperationCanceledException
            Thread.Sleep(100)
        Next
    End Sub
    ''' <summary>
    ''' 从在线配置和 API 获取需要连接的节点列表，并更新发现节点 ID。
    ''' 根据发现节点 ID，会有以下行为变化：
    '''   -1：作为房主，根据负载均衡选择一个发现节点。
    '''   0：作为加入者，但邀请码未提供发现节点 ID，使用回退发现节点。
    '''   >0：作为加入者，根据 ID 选择对应的发现节点；如果没有，使用回退发现节点。
    ''' </summary>
    ''' <summary>
    ''' 上次连接失败的临时黑名单节点，避免每次都优先撞同一批死节点。
    ''' </summary>
    Private Shared Function GetPeerBlacklist() As List(Of String)
        Try
            Return Settings.Get(Of String)("LinkPeerBlacklist").Split("|"c).
                Where(Function(p) Not String.IsNullOrWhiteSpace(p)).ToList()
        Catch
            Return New List(Of String)
        End Try
    End Function
    Private Shared Sub SavePeerBlacklist(List As List(Of String))
        Try
            Settings.Set("LinkPeerBlacklist", List.Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Distinct.Take(40).Join("|"))
        Catch ex As Exception
            Logger.Warn(ex, "保存联机节点黑名单失败")
        End Try
    End Sub
    ''' <summary>
    ''' 本次联机实际使用的节点，用于连接失败时拉黑。
    ''' </summary>
    Private LastPeersUsed As List(Of String) = Nothing

    Private Function GetTargetPeers() As List(Of String)
        Dim FinalPeers As New List(Of String), FinalDiscoverID As Integer = -1
        Dim FallbackDiscoverID = ServerConfig("Link")("DiscoverPeerId").ToObject(Of Integer)
        Dim FallbackDiscoverAddress As String = ServerConfig("Link")("DiscoverPeer").ToString()
        Try
            '从 API 获取节点列表
            Dim RawNodes As JObject
            Dim IsFallbackRawList As Boolean = False
            Try
                RawNodes = NetRequestByClient("https://uptime.easytier.cn/api/nodes?page=1&per_page=1000", RequireJson:=True).DeserializeJson()
            Catch exx As Exception
                Logger.Warn(exx, "从源站获取节点列表失败，将使用 CDN 缓存")
                RawNodes = NetRequestByClientRetry("https://easytier.meloong.com/?page=1&per_page=1000", RequireJson:=True).DeserializeJson()
                IsFallbackRawList = True
            End Try
            '分析节点列表
            Dim Nodes As New List(Of JObject) '负载会添加在 load 字段上
            Dim BlackList As List(Of String) = ServerConfig("Link")("PeersBlackList").Select(Function(p) p.ToString).ToList()
            For Each Node As JObject In RawNodes("data")("items")
                '状态检查
                Dim ID = Node("id").ToObject(Of Integer)
                If Not Node("is_active").ToObject(Of Boolean) OrElse Not Node("is_approved").ToObject(Of Boolean) Then Continue For
                If ID = DiscoverNodeID Then GoTo ForcedPass '若为指定的发现节点，忽略后续检查
                If ID = FallbackDiscoverID Then Continue For '不主动选取回退发现节点
                If BlackList.Contains(Node("address").ToString) Then Continue For 'ServerConfig 黑名单
                If Node("usage_percentage").ToObject(Of Double) = 0 AndAlso RandomInteger(1, 100) <> 1 Then Continue For '或许节点有问题才导致是 0 负载，让它只有 1% 概率被选中
                '标签检查
                Dim Tags = Node("tags").Select(Function(t) t.ToString).ToList
                If Not Tags.Contains("国内") OrElse Not Tags.Contains("MC中继") Then Continue For
                '计算负载并加入列表
ForcedPass:
                Dim Load As Double = Node("usage_percentage").ToObject(Of Double) '负载
                Load *= 110 - Node("health_percentage_24h").ToObject(Of Double) '可用率
                Node("load") = Load
                Nodes.Add(Node)
            Next
            '排序
            If Not IsFallbackRawList Then
                Nodes = Nodes.OrderBy(Function(n) n("load").ToObject(Of Double)).ToList() '按负载从低到高排序
            Else
                Nodes = Nodes.Shuffle().ToList() '回退到 CDN 缓存时，由于负载数据可能过期，直接随机选择
            End If
            '选取发现节点
            Dim SelectedDiscoverNode As JObject = Nothing
            If DiscoverNodeID = -1 Then '-1：作为房主，根据负载均衡选择一个发现节点
                SelectedDiscoverNode = Nodes.FirstOrDefault(Function(n) Not n("allow_relay").ToObject(Of Boolean))
            ElseIf DiscoverNodeID > 0 Then '>0：作为加入者，根据 ID 选择对应的发现节点；如果没有，使用回退发现节点
                SelectedDiscoverNode = Nodes.FirstOrDefault(Function(n) n("id").ToObject(Of Integer) = DiscoverNodeID)
                If SelectedDiscoverNode Is Nothing Then
                    Logger.Warn($"未找到 ID {DiscoverNodeID} 的发现节点")
                    Panic("房间已过期", "请让房主重新创建房间！")
                    Throw New OperationCanceledException
                End If
            End If
            If SelectedDiscoverNode Is Nothing Then '使用回退发现节点
                SelectedDiscoverNode = New JObject From {{"address", FallbackDiscoverAddress}, {"id", FallbackDiscoverID}}
                Logger.Warn("将使用回退发现节点")
            End If
            FinalPeers.Add(SelectedDiscoverNode("address").ToString())
            FinalDiscoverID = SelectedDiscoverNode("id").ToObject(Of Integer)
            Logger.Info($"发现节点：{SelectedDiscoverNode("address")} (ID: {FinalDiscoverID})")
            '选取中继节点
            If ModeDebug OrElse Not IsServerSide Then '房主只连接发现节点，不连接中继节点
                Dim RelayCount As Integer = ServerConfig("Link")("RandomPeer").ToObject(Of Integer)
                Dim RelayNodes = Nodes.Where(Function(n) n("allow_relay").ToObject(Of Boolean)).ToList()
                If RelayNodes.Count < RelayCount Then Throw New Exception($"可用的中继节点数量不足，需要 {RelayCount} 个，实际 {RelayNodes.Count} 个")
                FinalPeers.AddRange(RelayNodes.Take(RelayCount).Select(Function(n) n("address").ToString()))
            End If
        Catch ex As Exception
            ex.ThrowIfCanceled()
            Logger.Error(ex, "获取节点列表失败，联机质量可能受到影响", LogBehavior.Toast)
            FinalPeers.AddRange(ServerConfig("Link")("Peers").Select(Function(p) p.ToString))
            If FinalDiscoverID <= 0 Then
                FinalPeers.Add(FallbackDiscoverAddress)
                FinalDiscoverID = FallbackDiscoverID
            End If
        End Try
        '版本 1 兼容
        If CType(ServerConfig("Link"), JObject).ContainsKey("EnableForcedPeer") Then
            FinalPeers.Add("tcp://mc1.easytier.cn:55558")
            If FinalDiscoverID <= 0 Then FinalDiscoverID = 94
        End If
        '强制添加的节点
        FinalPeers.AddRange(ServerConfig("Link")("MandatoryPeers").Select(Function(p) p.ToString))
        '剔除上次连接失败的临时黑名单节点（保留第一个发现节点）
        Dim FailList As List(Of String) = GetPeerBlacklist()
        If FailList.Count > 0 AndAlso FinalPeers.Count > 0 Then
            Dim DiscoverAddress As String = FinalPeers(0)
            FinalPeers = FinalPeers.Where(Function(p) p = DiscoverAddress OrElse Not FailList.Contains(p)).ToList()
            Logger.Info($"已跳过上次连接失败的节点：{FailList.Join("，")}")
        End If
        '结束
        DiscoverNodeID = FinalDiscoverID
        Return FinalPeers.Distinct.ToList
    End Function

#End Region

#Region "进程与日志"

    ''' <summary>
    ''' EasyTier Core 进程。
    ''' </summary>
    Private Shared ProcessCore As Process
    Private Shared ProcessOutputHandle As AutoResetEvent, ProcessErrorHandle As AutoResetEvent

    ''' <summary>
    ''' 若程序正在运行，则结束程序进程。
    ''' 即使失败也不会抛出异常。
    ''' </summary>
    Public Shared Sub ProcessStop()
        Try
            '提权模式：先发停止信号，再清理临时释放的文件
            If ElevateStopFile IsNot Nothing Then
                ElevateStopFlag = True
                Try
                    IO.File.WriteAllText(ElevateStopFile, "stop")
                Catch
                End Try
                For i As Integer = 1 To 20
                    If ElevateProcess Is Nothing OrElse ElevateProcess.HasExited Then Exit For
                    Thread.Sleep(100)
                Next
                Try
                    If ElevateProcess IsNot Nothing AndAlso Not ElevateProcess.HasExited Then ElevateProcess.Kill()
                Catch
                End Try
                ElevateProcess = Nothing
                '清理临时释放的文件（保留提权启动器本身，它可能仍被系统占用）
                Try
                    If ElevateDir IsNot Nothing AndAlso IO.Directory.Exists(ElevateDir) Then
                        For Each F As String In IO.Directory.GetFiles(ElevateDir)
                            Try
                                IO.File.Delete(F)
                            Catch
                            End Try
                        Next
                    End If
                Catch ex2 As Exception
                    McDebugLog("清理联机提权临时文件失败：" & ex2.Message, LogLevel.Warn)
                End Try
                ElevateDir = Nothing
                ElevateStopFile = Nothing
            End If
            '关闭未捕获的进程
            For Each ProcessObject In Process.GetProcesses
                If ProcessObject.Id = ProcessCore?.Id Then Continue For
                If ProcessObject.ProcessName <> "联机模块" AndAlso ProcessObject.ProcessName <> "联机模块 CLI" Then Continue For
                Logger.Info($"停止残留的联机模块，PID：{ProcessObject.Id}，进程名：{ProcessObject.ProcessName}")
                CloseProcessGracefully(ProcessObject)
            Next
            '关闭由自身启动的进程
            If ProcessCore IsNot Nothing AndAlso Not ProcessCore.HasExited Then
                Logger.Info($"停止所启动的联机模块，PID：{ProcessCore.Id}")
                CloseProcessGracefully(ProcessCore)
                ProcessCore.Close()
                ProcessCore = Nothing
            End If
            '释放资源
            ProcessOutputHandle?.Dispose()
            ProcessErrorHandle?.Dispose()
        Catch ex As Exception
            Logger.Warn(ex, "停止联机模块失败")
        End Try
    End Sub
    ''' <summary>
    ''' 结束进程：先请 Windows 通知进程自行退出，超时后再强制结束，避免直接强杀留下残留。
    ''' </summary>
    Private Shared Sub CloseProcessGracefully(ProcessObject As Process)
        If ProcessObject Is Nothing Then Return
        Dim Pid As Integer
        Try
            If ProcessObject.HasExited Then Return
            Pid = ProcessObject.Id
        Catch
            Return
        End Try
        '第一段：不带 /F 的 taskkill，相当于请进程自行关闭
        Try
            Using Killer As Process = Process.Start(New ProcessStartInfo("taskkill", $"/PID {Pid} /T") With {
                .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True
            })
                Killer.WaitForExit(2000)
            End Using
            If ProcessObject.WaitForExit(1500) Then
                Logger.Info($"联机模块已正常退出，PID：{Pid}")
                Try
                    ProcessObject.Close()
                Catch
                End Try
                Return
            End If
        Catch ex As Exception
            Logger.Warn(ex, $"请求进程退出失败，将强制结束（PID {Pid}）")
        End Try
        '第二段：强制结束
        Try
            Logger.Info($"强制结束联机模块，PID：{Pid}")
            ProcessObject.Kill()
            ProcessObject.WaitForExit(1500)
            ProcessObject.Close()
        Catch ex As Exception
            Logger.Warn(ex, $"强制结束进程失败（PID {Pid}）")
        End Try
    End Sub

    ''' <summary>
    ''' 出现意外错误，给出错误信息并结束联机。
    ''' </summary>
    Private Sub Panic(Brief As String, Detail As String)
        '常见原因分析
        If Detail.Contains("failed to listen on ") Then
            Detail = $"监听端口失败。{vbCrLf}请点击重试，如果还是出现此错误，可以重启电脑解决。{vbCrLf}{vbCrLf}{Detail}"
        End If
        '显示信息
        If LinkState = LinkStates.Loading Then
            FailReason = Brief
            LinkLoader.Failed(New Exception(Detail))
        Else
            MyMsgBox(Detail, "联机出错：" & Brief, IsWarn:=True)
            ChangeState(LinkStates.Waiting)
            Telemetry("联机失败", "Exception", FilterUserName(Brief & "：" & Detail, "*"))
        End If
    End Sub

    ''' <summary>
    ''' 启动进程。
    ''' 若无管理员权限，则通过临时释放的提权启动器来启动联机模块（EasyTier 创建虚拟网卡需要管理员权限）。
    ''' </summary>
    Private Sub ProcessStart(Arguments As String)
        If Not IsRunAsAdmin() Then
            ProcessStartElevated(Arguments)
            Return
        End If
        Dim Info = New ProcessStartInfo With {
            .FileName = PathEasyTier & "联机模块.exe",
            .Arguments = Arguments,
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardError = True,
            .RedirectStandardOutput = True,
            .StandardOutputEncoding = Encoding.UTF8,
            .StandardErrorEncoding = Encoding.UTF8
        }
        Logger.Info($"正在启动 EasyTier：{Arguments}")
        ProcessCore = New Process With {.StartInfo = Info}
        Dim LogLineHandler =
        Sub(sender As Object, e As DataReceivedEventArgs, Handle As AutoResetEvent)
            Try
                If e.Data Is Nothing Then
                    Handle.[Set]()
                    Return
                End If
                ProcessLogLine(e.Data)
            Catch unused As ObjectDisposedException
            Catch ex As Exception
                Logger.Warn(ex, "读取 EasyTier 信息失败")
            End Try
        End Sub
        ProcessOutputHandle = New AutoResetEvent(False)
        AddHandler ProcessCore.OutputDataReceived, Sub(sender, e) LogLineHandler(sender, e, ProcessOutputHandle)
        ProcessErrorHandle = New AutoResetEvent(False)
        AddHandler ProcessCore.ErrorDataReceived, Sub(sender, e) LogLineHandler(sender, e, ProcessErrorHandle)
        ProcessCore.Start()
        ProcessCore.BeginOutputReadLine()
        ProcessCore.BeginErrorReadLine()
    End Sub

    '提权启动相关
    Private Shared ElevateDir As String
    Private Shared ElevateStopFile As String
    Private Shared ElevateLogPath As String
    Private Shared ElevateProcess As Process
    Private Shared ElevateReader As Thread
    Private Shared ElevateStopFlag As Boolean

    ''' <summary>
    ''' 通过临时释放的、带管理员清单的启动器来拉起联机模块。
    ''' 该启动器只做三件事：提权启动 EasyTier、把输出写进日志文件、收到停止信号后结束它。
    ''' </summary>
    ''' <summary>
    ''' 取得联机提权启动器的路径；若联机模块文件夹里没有，就从启动器自身目录补一份进去。
    ''' 提权启动器不随联机模块压缩包下载，必须由 PCL 自己释放。
    ''' </summary>
    Private Function EnsureAdminLauncher() As String
        Dim Target As String = PathEasyTier & "PCLAdminLaunch.exe"
        Dim Candidates As New List(Of String) From {
            Target,
            Paths.Base & "PCLAdminLaunch.exe",
            IO.Path.Combine(IO.Path.GetDirectoryName(Reflection.Assembly.GetExecutingAssembly().Location), "PCLAdminLaunch.exe")
        }
        Dim Found As String = Nothing
        For Each F As String In Candidates
            If Not String.IsNullOrEmpty(F) AndAlso IO.File.Exists(F) Then
                Found = F
                Exit For
            End If
        Next
        If Found Is Nothing Then Return Nothing
        If IO.Path.GetFullPath(Found).ToLower <> IO.Path.GetFullPath(Target).ToLower Then
            Try
                If Not IO.Directory.Exists(PathEasyTier) Then IO.Directory.CreateDirectory(PathEasyTier)
                IO.File.Copy(Found, Target, True)
                McDebugLog("已把提权启动器补全到联机模块文件夹：" & Target)
            Catch ex As Exception
                Logger.Warn(ex, "补充联机提权启动器失败")
            End Try
        End If
        Return If(IO.File.Exists(Target), Target, Found)
    End Function

    Private Sub ProcessStartElevated(Arguments As String)
        ElevateDir = Paths.AppDataThenName & "Elevate\"
        If Not IO.Directory.Exists(ElevateDir) Then IO.Directory.CreateDirectory(ElevateDir)
        Dim ShellExe As String = EnsureAdminLauncher()
        If ShellExe Is Nothing Then Throw New Exception("联机模块的提权启动器缺失，请重新下载启动器后再试")
        '释放提权启动器。若上一次的副本正被占用（如杀毒软件扫描、残留进程），改用带序号的新名称，避免整个联机失败
        Dim LocalExe As String = ElevateDir & "PCLAdminLaunch.exe"
        Dim Copied As Boolean = False
        For Attempt As Integer = 0 To 3
            If Attempt > 0 Then LocalExe = ElevateDir & $"PCLAdminLaunch-{GetUuid()}.exe"
            Try
                IO.File.Copy(ShellExe, LocalExe, True)
                Copied = True
                Exit For
            Catch ex As Exception
                Logger.Warn(ex, $"释放提权启动器失败（第 {Attempt + 1} 次，{LocalExe}）")
            End Try
        Next
        If Not Copied Then Throw New Exception("无法释放联机模块的提权启动器，请关闭杀毒软件后重试")
        ElevateStopFile = ElevateDir & "stop.signal"
        ElevateLogPath = ElevateDir & "easytier.log"
        Dim ArgsFile As String = ElevateDir & "args.txt"
        For Each F As String In {ElevateStopFile, ElevateLogPath, ArgsFile}
            Try
                If IO.File.Exists(F) Then IO.File.Delete(F)
            Catch
            End Try
        Next
        IO.File.WriteAllText(ArgsFile, Arguments, Encoding.UTF8)
        Logger.Info($"正在以管理员权限启动 EasyTier：{Arguments}")
        McDebugLog("准备以管理员权限启动联机模块，已释放提权启动器到：" & ElevateDir)
        ElevateStopFlag = False
        Dim TargetExe As String = PathEasyTier & "联机模块.exe"
        Dim ArgLine As String = """" & ElevateStopFile & """ """ & TargetExe & """ """ & ArgsFile & """ """ & ElevateLogPath & """"
        ElevateProcess = Process.Start(New ProcessStartInfo(LocalExe, ArgLine) With {
            .UseShellExecute = True,
            .Verb = "runas",
            .WindowStyle = ProcessWindowStyle.Hidden
        })
        '轮询日志文件
        ElevateReader = New Thread(
            Sub()
                Dim Pos As Long = 0
                Dim ErrorReported As Boolean = False
                Do While Not ElevateStopFlag
                    Try
                        If IO.File.Exists(ElevateLogPath) Then
                            Using Fs As New IO.FileStream(ElevateLogPath, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.ReadWrite)
                                If Fs.Length > Pos Then
                                    Fs.Position = Pos
                                    'leaveOpen 必须为 True，否则 StreamReader 关闭时会连带关闭 Fs，之后读 Position 会抛出无法访问已关闭的文件
                                    Using Sr As New IO.StreamReader(Fs, Encoding.UTF8, True, 1024, leaveOpen:=True)
                                        Do While Not Sr.EndOfStream
                                            Dim L As String = Sr.ReadLine()
                                            If L Is Nothing Then Exit Do
                                            If L.StartsWithF("__EXIT__") OrElse L.StartsWithF("__ERROR__") Then Continue Do
                                            ProcessLogLine(L)
                                        Loop
                                    End Using
                                    Pos = Fs.Position
                                End If
                            End Using
                        End If
                    Catch ex As ObjectDisposedException
                        '进程结束时的正常现象，忽略
                    Catch ex As IO.IOException
                        '文件正被写入，下一轮重试即可
                    Catch ex As Exception
                        If Not ErrorReported Then
                            ErrorReported = True
                            McDebugLog("读取联机模块日志失败：" & ex.Message, LogLevel.Warn)
                        End If
                    End Try
                    Thread.Sleep(200)
                Loop
            End Sub) With {.IsBackground = True, .Name = "联机模块日志"}
        ElevateReader.Start()
    End Sub
    Private Sub ProcessLogLine(Line As String)
        '记录日志
        Logger.Info(Line)
        LogHistory.Enqueue(Line)
        If LogHistory.Count >= 10 Then LogHistory.Dequeue()
        '检查日志内容
        If Line.ContainsIgnoreCase("new peer connection added") Then
            Logger.Warn($"已建立连接：{If(Line.RegexSeek("(?<=remote_addr.+?"")[^""}]{3,}"), Line)}")
            Update()
        ElseIf Line.ContainsIgnoreCase("peer connection removed") Then
            Logger.Warn($"已断开连接：{If(Line.RegexSeek("(?<=remote_addr.+?"")[^""}]{3,}"), Line)}")
            Update()
        End If
    End Sub
    Private LogHistory As New Queue(Of String)(10)

#End Region

#Region "CLI 节点信息获取"

    Private Class Peer
        ''' <summary>
        ''' 该节点的类型。
        ''' </summary>
        Public ReadOnly Type As Types
        Public Enum Types
            ''' <summary>
            ''' 客户端。
            ''' </summary>
            Client
            ''' <summary>
            ''' 服务器。
            ''' </summary>
            Server
            ''' <summary>
            ''' 公共节点。
            ''' </summary>
            Misc
            ''' <summary>
            ''' 自己，或者自己的重复（它可能返回多个自己）。
            ''' </summary>
            Self
        End Enum
        ''' <summary>
        ''' 与该节点的延迟 (ms)。
        ''' 若是自己则为 0。
        ''' </summary>
        Public ReadOnly Ping As Double
        ''' <summary>
        ''' 名称。
        ''' </summary>
        Public ReadOnly Name As String
        ''' <summary>
        ''' 是否通过中继连接。
        ''' </summary>
        Public ReadOnly Relay As Boolean
        ''' <summary>
        ''' NAT 类型。
        ''' </summary>
        Public ReadOnly NATType As NATTypes

        ''' <summary>
        ''' 从 CLI 给出的信息分析对应的数据。
        ''' </summary>
        Public Sub New(Info As JObject)
            '类别
            Dim PeerName = Info("hostname").ToString
            If Info("cost").ToString = "Local" Then
                Type = Types.Self
            ElseIf PeerName.StartsWithF("Client") Then
                Type = Types.Client
            ElseIf Info("ipv4") = "10.114.114.114" Then '只允许这个 IP 作为房主，避免网络被多个房主搞炸的情况
                Type = Types.Server
            Else
                Type = Types.Misc
            End If
            '基础信息
            Double.TryParse(Info("lat_ms"), NumberStyles.Any, CultureInfo.InvariantCulture, Ping)
            Name = PeerName
            Relay = Info("cost").ToString.ContainsIgnoreCase("relay")
            NATType = EnumUtils.FromString(Of NATTypes)(Info("nat_type"))
        End Sub
        Public Overrides Function ToString() As String
            Return $"{Type} - {Name} - Ping {Ping:0.0}ms [中继? {Relay}] - NAT {NATType}"
        End Function
    End Class
    Private Enum NATTypes
        'https://github.com/EasyTier/EasyTier/blob/6bb2fd9a15ab2499bdeabdcc3a925e9bd9aebf50/easytier/src/proto/common.proto#L129
        Unknown = 0
        OpenInternet = 1
        NoPAT = 2
        FullCone = 3
        Restricted = 4
        PortRestricted = 5
        Symmetric = 6
        SymUdpFirewall = 7
        SymmetricEasyInc = 8
        SymmetricEasyDec = 9
        ''' <summary>
        ''' 尚未获取。
        ''' </summary>
        Pending = 10
    End Enum

    ''' <summary>
    ''' 当前的节点列表，使用 RefreshPeerLoader 来刷新。
    ''' 若尚未成功获取过则为 Nothing，但保证在加载完成后至少是一个列表。
    ''' </summary>
    Private Peers As List(Of Peer) = Nothing
    ''' <summary>
    ''' 自己的 NAT 类型。
    ''' </summary>
    Private NATType As NATTypes = NATTypes.Pending

    ''' <summary>
    ''' 调用 EasyTier CLI 获取已连接节点信息。
    ''' 这会过滤掉尚未完成连接的其他节点以及自己。
    ''' 若在加载完成后连续获取失败 3 次，则会强制断开连接。
    ''' </summary>
    Private RefreshPeerLoader As New LoaderTask(Of Integer, List(Of Peer))("EasyTier CLI", AddressOf RefreshPeer)
    ''' <summary>
    ''' 调用联机模块 CLI 并捕获输出，超时返回空串。
    ''' </summary>
    Private Function RunCli(Args As String) As String
        Dim ExePath As String = PathEasyTier & "联机模块 CLI.exe"
        If Not FileUtils.Exists(ExePath) Then Return ""
        Dim Psi As New ProcessStartInfo With {
            .FileName = ExePath,
            .Arguments = Args,
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8
        }
        Dim P As Process = Process.Start(Psi)
        Dim OutTask = P.StandardOutput.ReadToEndAsync()
        Dim ErrTask = P.StandardError.ReadToEndAsync()
        If Not P.WaitForExit(3000) Then
            Try
                P.Kill()
            Catch
            End Try
        End If
        Dim OutText As String = If(OutTask.Wait(3000), OutTask.Result, "")
        Dim ErrText As String = If(ErrTask.Wait(500), ErrTask.Result, "")
        If String.IsNullOrWhiteSpace(OutText) Then
            Dim ExitCode As String = If(P.HasExited, P.ExitCode.ToString(), "未退出")
            McDebugLog($"联机模块 CLI 无输出（退出码 {ExitCode}，参数 {Args}）：{If(ErrText, "").Trim}", LogLevel.Warn)
        End If
        Return OutText
    End Function
    Private Sub RefreshPeer()
        Try
            Dim CliResult As String = RunCli($"-o json -p 127.0.0.1:{RPCPort} peer")
            '解析
            If Not CliResult.Contains("lat_ms") Then Throw New Exception("CLI 调用失败：" & vbCrLf & CliResult)
            If GetUuid() Mod If(ModeDebug, 23, 103) = 0 Then Logger.Info($"CLI 输出抽样：{vbCrLf}{CliResult}")
            Dim NewPeers As New List(Of Peer)
            For Each Line As JObject In CType(CliResult.DeserializeJson(), JArray)
                Try
                    Dim Peer = New Peer(Line)
                    If Peer.Type = Peer.Types.Self Then
                        NATType = Peer.NATType '记录自己的 NAT
                    Else
                        NewPeers.Add(Peer)
                    End If
                Catch exx As Exception
                    Logger.Warn(exx, $"错误的信息（{Line}）")
                End Try
            Next
            '完成
            Peers = NewPeers
            FailCount = 0
        Catch ex As Exception
            If LinkState = LinkStates.Finished Then
                Logger.Warn(ex, "获取节点信息失败")
                FailCount += 1
                If FailCount >= 4 Then Panic("获取节点信息失败", ex.Message)
            Else
                '尚未连接完成时内核实例还在创建，查询失败是正常现象，不刷警告
                Logger.Info("获取节点信息失败（尚未连接完成）：" & ex.Message.Replace(vbCrLf, " "))
            End If
        End Try
    End Sub
    ''' <summary>
    ''' CLI 调用连续失败的次数。
    ''' </summary>
    Private FailCount As Integer = 0

    ''' <summary>
    ''' 根据当前的节点列表获取 Ping 值。
    ''' 服务端会返回所有节点中最低的 Ping，客户端会返回服务端的 Ping。
    ''' 0 代表尚不可用。
    ''' </summary>
    ''' <summary>
    ''' 网络波动导致节点全部掉线的连续秒数。EasyTier 会自动重连，给宽限时间，不立刻退房。
    ''' </summary>
    Private EmptyPeerTicks As Integer = 0
    Private Const PeerLostGraceTicks As Integer = 10

    Private Function GetPeerPing() As Double
        Dim Peer = GetTargetPeer()
        If Peer Is Nothing Then Return 0
        Return Peer.Ping
    End Function
    ''' <summary>
    ''' 服务端会返回所有节点中 Ping 大于 0 最低的那一个，客户端会返回服务端。
    ''' 若没有则为 Nothing。
    ''' </summary>
    Private Function GetTargetPeer() As Peer
        If Peers Is Nothing Then Return Nothing
        Dim Targets As IEnumerable(Of Peer)
        If IsServerSide Then
            Targets = Peers.Where(Function(p) p.Ping > 0)
        Else
            Targets = Peers.Where(Function(p) p.Type = Peer.Types.Server AndAlso p.Ping > 0)
        End If
        If Not Targets.Any Then Return Nothing
        '返回 Ping 且最低的那个
        Dim MinPing = Targets.Min(Function(p) p.Ping)
        Return Targets.First(Function(p) p.Ping = MinPing)
    End Function

    ''' <summary>
    ''' 获取当前房间中的人数，包括自己。
    ''' 0 代表不可用。
    ''' </summary>
    Private ReadOnly Property PeopleCount As Integer
        Get
            If Peers Is Nothing Then Return 0
            Return Peers.Where(Function(p) p.Type <> Peer.Types.Misc).Count() + 1 '加上自己
        End Get
    End Property

#End Region

#Region "定时任务"

    '启动
    Private Sub StartTimerThread() Handles Me.Loaded
        Static IsTimerStarted As Boolean = False
        If IsTimerStarted Then Return
        RunInNewThread(
        Sub()
            Dim Counter As Integer = 0
            Do While True
                Try
                    Thread.Sleep(200)
                    Counter += 200
                    '每秒执行一次
                    If Counter >= 1000 Then
                        Counter = 0
                        Update()
                    End If
                    '每 200ms 更新进度条
                    If LinkState = LinkStates.Loading Then RunInUi(AddressOf UpdateProgressBar)
                Catch ex As Exception
                    Logger.Error(ex, "联机模块主时钟出错")
                    Thread.Sleep(10000)
                End Try
            Loop
        End Sub, "Link Timer")
    End Sub

    '每秒或进入页面时触发
    Private Sub Update() Handles Me.Loaded
        If LinkState <> LinkStates.Finished Then Return
        '重新获取信息
        SyncLock RefreshPeerLoader.LockState
            If RefreshPeerLoader.State <> LoadState.Loading Then RefreshPeerLoader.Start(IsForceRestart:=True)
        End SyncLock
        '更新 UI
        If FrmMain.PageCurrent = FormMain.PageType.Link Then
            RunInUi(
            Sub()
                'Logo 旋转动画
                AniStart(AaRotateTransform(ImgFinishLogo, 500, 5000), "Link Logo Rotation")
                '房间面板
                RefreshRoomPanel()
                If RoomPanelShown Then Return '房间面板已经显示全部信息，无需继续更新结果卡片
                'Ping
                Dim Ping As Double = GetPeerPing()
                Dim Connecting As Boolean = Ping Mod 500 = 0 OrElse $"{Ping:0.0}" = "1.0" OrElse FailCount > 0 OrElse EmptyPeerTicks > 0
                If Connecting Then
                    LabFinishPing.Text = If(EmptyPeerTicks > 0, "重连中", "连接优化中")
                Else
                    LabFinishPing.Text = If(Ping >= 10, $"{Ping:0} ms", $"{Ping:0.0} ms")
                End If
                '人数显示
                LabFinishPlayer.Text = PeopleCount & "  人"
                '------------------------
                '  提示条
                '------------------------
                HintFinish.Visibility = Visibility.Collapsed
                If EmptyPeerTicks > 0 Then
                    HintFinish.Text = $"网络波动，正在自动重连……（还剩 {Math.Max(0, PeerLostGraceTicks - EmptyPeerTicks)} 秒）"
                    HintFinish.Visibility = Visibility.Visible
                    HintFinish.Theme = MyHint.Themes.Yellow
                    Return
                End If
                If IsServerSide Then Return '服务端没有需要显示的提示
                If Connecting Then Return '连接稳定过程中不显示提示
                '中继提示
                Dim Server As Peer = GetTargetPeer()
                If Server Is Nothing Then Return
                If Server.Relay Then
                    If NATType >= NATTypes.Symmetric AndAlso Server.NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "你和房主的网络环境都不太好，"
                    ElseIf NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "你的网络环境不太好，"
                    ElseIf Server.NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "房主的网络环境不太好，"
                    Else
                        HintFinish.Text = "你或者房主的网络环境不太好，"
                    End If
                    If String.IsNullOrWhiteSpace(Settings.Get(Of String)("LinkCustomPeer")) Then
                        HintFinish.Text &= "正使用社区节点进行中继。"
                    Else
                        HintFinish.Text &= "正通过自定义节点进行中继。"
                    End If
                    HintFinish.Visibility = Visibility.Visible
                    HintFinish.Theme = MyHint.Themes.Yellow
                    Return
                End If
                '环境比房主更好的提示
                If NATType >= NATTypes.PortRestricted Then Return '自身的 NAT 为 2 或更好
                If Server.NATType < NATTypes.PortRestricted Then Return '房主的 NAT 为 3 或更差
                Dim OtherPlayers = Peers.Where(Function(p) p.Type = Peer.Types.Client).ToList()
                If Not OtherPlayers.Any() Then Return '房间里还有其他玩家
                If OtherPlayers.Any(Function(p) p.Relay) Then Return '自己可以与所有玩家打洞
                If OtherPlayers.All(Function(p) p.NATType < NATTypes.PortRestricted) Then Return '任意其他玩家的 NAT 为 3 或更差
                HintFinish.Visibility = Visibility.Visible
                HintFinish.Theme = MyHint.Themes.Blue
                HintFinish.Text = "你的网络环境比房主更好！如果你来当房主，其他玩家或许能更加流畅！"
            End Sub)
        End If
        '检查核心状态
        CheckCrash()
        '检查节点状态（网络波动时 EasyTier 会自动重连，先宽限几秒，不要一断就退房）
        Dim HasServer As Boolean = IsServerSide OrElse Peers.Any(Function(p) p.Type = Peer.Types.Server)
        If Not Peers.Any OrElse Not HasServer Then
            EmptyPeerTicks += 1
            If EmptyPeerTicks >= PeerLostGraceTicks Then
                If Not Peers.Any Then
                    Panic("网络连接已断开", "请检查你的网络环境是否正常。")
                Else
                    MyMsgBox("房主已离开房间！", "联机结束")
                    ChangeState(LinkStates.Waiting)
                End If
            End If
            Return
        End If
        EmptyPeerTicks = 0
        '广播联机房间端口
        If Not IsServerSide Then
            Try
                Static BroadcastSocket As New Socket(SocketType.Dgram, ProtocolType.Udp)
                BroadcastSocket.SendTo(
                    Encoding.UTF8.GetBytes($"[MOTD]PCL（改版）联机房间[/MOTD][AD]{ClientPort}[/AD]"),
                    SocketFlags.None,
                    New IPEndPoint(IPAddress.Loopback, 4445))
            Catch ex As Exception
                Logger.Warn(ex, "广播联机房间端口失败")
            End Try
        End If
    End Sub
    ''' <summary>
    ''' 检查联机模块是否崩溃。
    ''' </summary>
    Private Sub CheckCrash()
        '提权模式：以提权壳进程是否存活为准
        If ElevateProcess IsNot Nothing Then
            If Not ElevateProcess.HasExited Then Return
            Panic("联机模块已崩溃", "近期日志：" & vbCrLf & LogHistory.Join(vbCrLf))
            Return
        End If
        If ProcessCore IsNot Nothing AndAlso Not ProcessCore.HasExited Then Return
        Panic("联机模块已崩溃", "近期日志：" & vbCrLf & LogHistory.Join(vbCrLf))
    End Sub

#End Region

End Class
