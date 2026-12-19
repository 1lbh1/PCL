''' <summary>
''' 自定义标签弹窗：列出本机保存过的标签供勾选，也可以输入新标签；确定后返回逗号分隔的标签串，取消返回 Nothing。
''' </summary>
Public Class MyMsgTagSelect

    Private ReadOnly MyConverter As MyMsgBoxConverter
    Private ReadOnly Uuid As Integer = GetUuid()

    Public Sub New(Converter As MyMsgBoxConverter)
        Try
            InitializeComponent()
            Btn1.Name = Btn1.Name & GetUuid()
            Btn2.Name = Btn2.Name & GetUuid()
            MyConverter = Converter
            LabTitle.Text = Converter.Title
            Btn1.Text = Converter.Button1
            If Converter.IsWarn Then
                Btn1.ColorType = MyButton.ColorState.Red
                LabTitle.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushRedLight")
            End If
            Btn2.Text = Converter.Button2
            Btn2.Visibility = If(Converter.Button2 = "", Visibility.Collapsed, Visibility.Visible)
            ShapeLine.StrokeThickness = GetWPFSize(1)
            '以前保存过的自定义标签做成勾选项
            Dim Saved As String = TryCast(Converter.Content, String)
            If Not String.IsNullOrWhiteSpace(Saved) Then
                For Each Item As String In Saved.Split(New Char() {","c, "，"c, "、"c}, StringSplitOptions.RemoveEmptyEntries)
                    Dim T As String = Item.Trim()
                    If T = "" Then Continue For
                    PanTags.Children.Add(New MyCheckBox With {
                        .Text = T,
                        .Margin = New Thickness(0, 3, 18, 3),
                        .Checked = True
                    })
                Next
            End If
            '没有任何已保存的标签时，把提示改成只输入
            If PanTags.Children.Count = 0 Then LabHint.Text = "还没有保存过自定义标签，在下面输入新标签（多个用逗号分隔），确定后会记到本机，下次可以直接勾选。"
        Catch ex As Exception
            Logger.Error(ex, "标签弹窗初始化失败", LogBehavior.Toast)
        End Try
    End Sub

    Private Sub Load(sender As Object, e As EventArgs) Handles MyBase.Loaded
        Try
            If Btn2.IsVisible AndAlso Not Btn1.ColorType = MyButton.ColorState.Red Then Btn1.ColorType = MyButton.ColorState.Highlight
            Opacity = 0
            AniStart(AaColor(FrmMain.PanMsg, Grid.BackgroundProperty, If(MyConverter.IsWarn, New MyColor(140, 80, 0, 0), New MyColor(90, 0, 0, 0)) - FrmMain.PanMsg.Background, 200), "PanMsg Background")
            AniStart({
                AaOpacity(Me, 1, 120, 60),
                AaDouble(Sub(i) TransformPos.Y += i, -TransformPos.Y, 300, 60, New AniEaseOutBack(AniEasePower.Weak)),
                AaDouble(Sub(i) TransformRotate.Angle += i, -TransformRotate.Angle, 300, 60, New AniEaseOutFluent(AniEasePower.Weak))
            }, "MyMsgBox " & Uuid)
            Logger.Info($"标签弹窗：{LabTitle.Text}")
        Catch ex As Exception
            Logger.Error(ex, "标签弹窗加载失败", LogBehavior.Toast)
        End Try
    End Sub

    Private Sub Close()
        MyConverter.WaitFrame.Continue = False
        Interop.ComponentDispatcher.PopModal()
        AniStart({
            AaCode(
            Sub()
                If Not WaitingMyMsgBox.Any() Then
                    AniStart(AaColor(FrmMain.PanMsg, Grid.BackgroundProperty, New MyColor(0, 0, 0, 0) - FrmMain.PanMsg.Background, 200, Ease:=New AniEaseOutFluent(AniEasePower.Weak)))
                End If
            End Sub, 30),
            AaOpacity(Me, -Opacity, 80, 20),
            AaDouble(Sub(i) TransformPos.Y += i, 20 - TransformPos.Y, 150, 0, New AniEaseOutFluent),
            AaDouble(Sub(i) TransformRotate.Angle += i, 6 - TransformRotate.Angle, 150, 0, New AniEaseInFluent(AniEasePower.Weak)),
            AaCode(Sub() CType(Parent, Grid).Children.Remove(Me), , True)
        }, "MyMsgBox " & Uuid)
    End Sub

    Public Sub Btn1_Click() Handles Btn1.Click
        If MyConverter.IsExited Then Return
        Dim Result As New List(Of String)
        For Each Child As Object In PanTags.Children
            Dim Chip As MyCheckBox = TryCast(Child, MyCheckBox)
            If Chip IsNot Nothing AndAlso Chip.Checked Then
                Dim T As String = Chip.Text.Trim()
                If T <> "" AndAlso Not Result.Contains(T) Then Result.Add(T)
            End If
        Next
        For Each Part As String In TextNew.Text.Split(New Char() {","c, "，"c, "、"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
            Dim T As String = Part.Trim()
            If T <> "" AndAlso Not Result.Contains(T) Then Result.Add(T)
        Next
        MyConverter.IsExited = True
        MyConverter.Result = String.Join(",", Result)
        Close()
    End Sub

    Public Sub Btn2_Click() Handles Btn2.Click
        If MyConverter.IsExited Then Return
        MyConverter.IsExited = True
        MyConverter.Result = Nothing
        Close()
    End Sub

    Private Sub Drag(sender As Object, e As MouseButtonEventArgs) Handles PanBorder.MouseLeftButtonDown, LabTitle.MouseLeftButtonDown
        On Error Resume Next
        If e.GetPosition(ShapeLine).Y <= 2 Then FrmMain.DragMove()
    End Sub

End Class