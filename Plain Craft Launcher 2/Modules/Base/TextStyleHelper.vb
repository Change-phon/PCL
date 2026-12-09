Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media

Friend NotInheritable Class TextStyleHelper

    Private Shared _Initialized As Boolean
    Private Shared ReadOnly BaseSizeProperty As DependencyProperty =
        DependencyProperty.RegisterAttached("BaseSize", GetType(Double), GetType(TextStyleHelper), New PropertyMetadata(0.0))

    Public Shared Sub EnsureInitialized()
        If _Initialized Then Return
        _Initialized = True
        EventManager.RegisterClassHandler(GetType(TextBlock), FrameworkElement.LoadedEvent,
            New RoutedEventHandler(AddressOf TextBlockLoaded))
    End Sub

    Private Shared Sub TextBlockLoaded(sender As Object, e As RoutedEventArgs)
        ApplyToTextBlock(TryCast(sender, TextBlock))
    End Sub

    Public Shared Sub ApplyAll(Root As DependencyObject)
        If Root Is Nothing Then Return
        EnsureInitialized()
        ApplyRecursive(Root)
    End Sub

    Private Shared Sub ApplyRecursive(Element As DependencyObject)
        If Element Is Nothing Then Return
        Dim Block = TryCast(Element, TextBlock)
        If Block IsNot Nothing Then
            ApplyToTextBlock(Block)
            Return
        End If
        Dim Count = VisualTreeHelper.GetChildrenCount(Element)
        For i = 0 To Count - 1
            ApplyRecursive(VisualTreeHelper.GetChild(Element, i))
        Next
    End Sub

    Private Shared Sub ApplyToTextBlock(Block As TextBlock)
        If Block Is Nothing Then Return
        Try
            Dim BaseSize = CDbl(Block.GetValue(BaseSizeProperty))
            If BaseSize <= 0 Then
                BaseSize = Block.FontSize
                Block.SetValue(BaseSizeProperty, BaseSize)
            End If
            Dim RawScale = Settings.Get(Of Integer)("UiTextSize")
            If RawScale < 70 Then RawScale = 100
            Dim Scale = Math.Max(70, Math.Min(130, RawScale)) / 100
            Dim TargetSize = BaseSize * Scale
            Dim FontOption = Settings.Get(Of Integer)("UiFontFamily")
            If FontOption >= 5 Then
                Dim Unit = If(FontOption = 5, 10.0, 12.0)
                TargetSize = Math.Max(Unit, Math.Round(TargetSize / Unit, MidpointRounding.AwayFromZero) * Unit)
                TextOptions.SetTextRenderingMode(Block, TextRenderingMode.Aliased)
                TextOptions.SetTextFormattingMode(Block, TextFormattingMode.Display)
            Else
                TextOptions.SetTextRenderingMode(Block, TextRenderingMode.Auto)
                TextOptions.SetTextFormattingMode(Block, TextFormattingMode.Ideal)
            End If
            Block.FontSize = TargetSize
        Catch
            '设置尚未初始化时保持原样
        End Try
    End Sub

End Class
