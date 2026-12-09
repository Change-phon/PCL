'由于包含加解密等安全信息，本文件中的部分代码已被删除

Friend Module ModSecret

    '标注 PCL 的不同分支，仅用于替换标记
    Public Const VersionBranchMain As String = "OpenSource"
    '在开源版的注册表与常规版的注册表隔离，以防数据冲突
    Public Const RegFolder As String = "PCLDebug"
    '用于微软登录的 ClientId
    Public OAuthClientId As String = If(
        Not String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PCL_MS_CLIENT_ID")),
        Environment.GetEnvironmentVariable("PCL_MS_CLIENT_ID"),
        "fe72edc2-3a6f-4280-90e8-e2beb64ce7e1")
    'CurseForge API Key
    Public CurseForgeAPIKey As String = If(Environment.GetEnvironmentVariable("PCL_CURSEFORGE_API_KEY"), "")
    '用于匿名数据收集的腾讯云日志服务上报 URL，形如 https://{region}.cls.tencentcs.com/track?topic_id={topic_id}
    Public Const ClsBaseUrl As String = ""

#Region "网络鉴权"

    Friend Function SecretCdnSign(UrlWithMark As String) As String
        If Not UrlWithMark.EndsWithF("{CDN}") Then Return UrlWithMark
        Return UrlWithMark.Replace("{CDN}", "").Replace(" ", "%20")
    End Function
    ''' <summary>
    ''' 设置 Headers 的 UA、Referer。
    ''' </summary>
    Friend Sub SecretHeadersSign(Url As String, ByRef Req As HttpRequestMessage, Optional SimulateBrowserHeaders As Boolean = False)
        If Not Req.Headers.UserAgent.Any Then
            If Url.Contains("baidupcs.com") OrElse Url.Contains("baidu.com") Then
                Req.Headers.Add("User-Agent", "LogStatistic")  '#4951
            ElseIf SimulateBrowserHeaders Then
                Req.Headers.Add("User-Agent", $"PCL2/{VersionBaseName}.{CInt(BuildType)} Mozilla/5.0 AppleWebKit/537.36 Chrome/63.0.3239.132 Safari/537.36")
            Else
                Req.Headers.Add("User-Agent", $"PCL2/{VersionBaseName}.{CInt(BuildType)}")
            End If
        End If
        If Not SimulateBrowserHeaders Then Req.Headers.Add("Referer", $"http://{VersionCode}.open.pcl2.server/")
        If Url.Contains("api.curseforge.com") OrElse Url.Contains("forgecdn.net") Then Req.Headers.Add("x-api-key", CurseForgeAPIKey)
    End Sub

#End Region

#Region "主题"

    Public Color1 As New MyColor(52, 61, 74)
    Public Color2 As New MyColor(11, 91, 203)
    Public Color3 As New MyColor(19, 112, 243)
    Public Color4 As New MyColor(72, 144, 245)
    Public Color5 As New MyColor(150, 192, 249)
    Public Color6 As New MyColor(213, 230, 253)
    Public Color7 As New MyColor(222, 236, 253)
    Public Color8 As New MyColor(234, 242, 254)
    Public ColorBg0 As New MyColor(150, 192, 249)
    Public ColorBg1 As New MyColor(190, Color7)
    Public ColorGray1 As New MyColor(64, 64, 64)
    Public ColorGray2 As New MyColor(115, 115, 115)
    Public ColorGray3 As New MyColor(140, 140, 140)
    Public ColorGray4 As New MyColor(166, 166, 166)
    Public ColorGray5 As New MyColor(204, 204, 204)
    Public ColorGray6 As New MyColor(235, 235, 235)
    Public ColorGray7 As New MyColor(240, 240, 240)
    Public ColorGray8 As New MyColor(245, 245, 245)
    Public ColorSemiTransparent As New MyColor(1, Color8)

    Public ThemeNow As Integer = -1
    Public ColorHue As Integer = 210, ColorSat As Integer = 85, ColorLightAdjust As Integer = 0, ColorHueTopbarDelta As OneOf(Of Integer, Integer()) = 0
    Public ThemeDontClick As Integer = 0
    Private ReadOnly Property ThemeMode As Integer
        Get
            Try
                Return Settings.Get(Of Integer)("UiThemeMode")
            Catch
                Return 0
            End Try
        End Get
    End Property

    Private ReadOnly Property FollowSystemTheme As Boolean
        Get
            Return ThemeMode = 0
        End Get
    End Property

    Friend ReadOnly Property IsDarkTheme As Boolean
        Get
            Return DarkMode
        End Get
    End Property

    Private ReadOnly Property DarkMode As Boolean
        Get
            Select Case ThemeMode
                Case 2 : Return True
                Case 1 : Return False
                Case Else : Return SystemThemeIsDark()
            End Select
        End Get
    End Property

    Private ReadOnly SystemThemeTimer As New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromSeconds(2)}
    Private SystemThemeWatcherReady As Boolean
    Private LastSystemDark As Boolean

    Private Function SystemThemeIsDark() As Boolean
        Try
            Return Convert.ToInt32(RegistryUtils.TryRead(
                "HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1)) = 0
        Catch
            Return False
        End Try
    End Function

    Private Sub InitSystemThemeWatcher()
        If SystemThemeWatcherReady Then Return
        SystemThemeWatcherReady = True
        LastSystemDark = SystemThemeIsDark()
        AddHandler SystemThemeTimer.Tick,
            Sub()
                If Not FollowSystemTheme Then Return
                Dim NowDark = SystemThemeIsDark()
                If NowDark = LastSystemDark Then Return
                LastSystemDark = NowDark
                ThemeRefresh()
            End Sub
        SystemThemeTimer.Start()
    End Sub

    Public Sub ThemeRefresh(Optional NewTheme As Integer = -1)
        Try
            If ThemeNow = NewTheme AndAlso NewTheme >= 0 Then Return
            If NewTheme >= 0 Then ThemeNow = NewTheme
            ApplyThemePalette(ThemeNow)
            Dim Darken = Math.Max(0, Math.Min(40, Settings.Get(Of Integer)("UiLauncherDarken")))

            Color1 = New MyColor().FromHSL2(ColorHue, ColorSat * 0.2, Math.Max(4, 25 + ColorLightAdjust * 0.3 - Darken * 0.35))
            Color2 = New MyColor().FromHSL2(ColorHue, ColorSat, Math.Max(8, 45 + ColorLightAdjust - Darken))
            Color3 = New MyColor().FromHSL2(ColorHue, ColorSat, Math.Max(12, 55 + ColorLightAdjust - Darken))
            Color4 = New MyColor().FromHSL2(ColorHue, ColorSat, Math.Max(18, 65 + ColorLightAdjust - Darken))
            Color5 = New MyColor().FromHSL2(ColorHue, ColorSat, Math.Max(30, 80 + ColorLightAdjust * 0.4 - Darken * 0.5))
            Color6 = New MyColor().FromHSL2(ColorHue, ColorSat, Math.Max(45, 91 + ColorLightAdjust * 0.1 - Darken * 0.2))
            Color7 = New MyColor().FromHSL2(ColorHue, ColorSat, 95)
            Color8 = New MyColor().FromHSL2(ColorHue, ColorSat, 97)
            If ThemeNow = 14 Then
                '自定义主题的背景保持中性，只让顶栏和强调色使用自定义色
                Color6 = New MyColor(245, 245, 245)
                Color7 = New MyColor(248, 248, 248)
                Color8 = New MyColor(252, 252, 252)
            End If
            If DarkMode Then ApplyDarkPalette()
            ColorBg0 = Color4 * 0.4 + Color5 * 0.4 + ColorGray4 * 0.2
            ColorBg1 = New MyColor(190, Color7)

            ColorSemiTransparent = New MyColor(1, Color8)
            Application.Current.Resources("ColorBrush1") = New SolidColorBrush(Color1)
            Application.Current.Resources("ColorBrush2") = New SolidColorBrush(Color2)
            Application.Current.Resources("ColorBrush3") = New SolidColorBrush(Color3)
            Application.Current.Resources("ColorBrush4") = New SolidColorBrush(Color4)
            Application.Current.Resources("ColorBrush5") = New SolidColorBrush(Color5)
            Application.Current.Resources("ColorBrush6") = New SolidColorBrush(Color6)
            Application.Current.Resources("ColorBrush7") = New SolidColorBrush(Color7)
            Application.Current.Resources("ColorBrush8") = New SolidColorBrush(Color8)
            Application.Current.Resources("ColorBrushBg0") = New SolidColorBrush(ColorBg0)
            Application.Current.Resources("ColorBrushBg1") = New SolidColorBrush(ColorBg1)
            Application.Current.Resources("ColorObject1") = CType(Color1, Color)
            Application.Current.Resources("ColorObject2") = CType(Color2, Color)
            Application.Current.Resources("ColorObject3") = CType(Color3, Color)
            Application.Current.Resources("ColorObject4") = CType(Color4, Color)
            Application.Current.Resources("ColorObject5") = CType(Color5, Color)
            Application.Current.Resources("ColorObject6") = CType(Color6, Color)
            Application.Current.Resources("ColorObject7") = CType(Color7, Color)
            Application.Current.Resources("ColorObject8") = CType(Color8, Color)
            Application.Current.Resources("ColorObjectBg0") = CType(ColorBg0, Color)
            Application.Current.Resources("ColorObjectBg1") = CType(ColorBg1, Color)
            If DarkMode Then
                Application.Current.Resources("ColorBrushCard") = New SolidColorBrush(Color.FromArgb(214, 24, 35, 30))
                Application.Current.Resources("ColorBrushCardBorder") = New SolidColorBrush(Color.FromArgb(95, 120, 150, 135))
                Application.Current.Resources("ColorBrushTopNavSelected") = New SolidColorBrush(Color.FromArgb(48, 255, 255, 255))
                Application.Current.Resources("ColorBrushTopNavPressed") = New SolidColorBrush(Color.FromArgb(64, 255, 255, 255))
                Application.Current.Resources("ColorBrushTopNavHover") = New SolidColorBrush(Color.FromArgb(28, 255, 255, 255))
                Application.Current.Resources("ColorBrushTopNavText") = New SolidColorBrush(Color.FromRgb(255, 255, 255))
            Else
                Application.Current.Resources("ColorBrushCard") = New SolidColorBrush(Color.FromArgb(185, 252, 253, 250))
                Application.Current.Resources("ColorBrushCardBorder") = New SolidColorBrush(Color.FromArgb(95, 255, 255, 255))
                Application.Current.Resources("ColorBrushTopNavSelected") = New SolidColorBrush(Color.FromRgb(255, 255, 255))
                Application.Current.Resources("ColorBrushTopNavPressed") = New SolidColorBrush(Color.FromRgb(242, 247, 244))
                Application.Current.Resources("ColorBrushTopNavHover") = New SolidColorBrush(Color.FromRgb(230, 240, 234))
                Application.Current.Resources("ColorBrushTopNavText") = New SolidColorBrush(CType(Color3, Color))
            End If
            Dim NormalBorder As Color, HighlightBorder As Color, HoverBorder As Color
            Select Case Settings.Get(Of Integer)("UiButtonBorder")
                Case 1 : NormalBorder = Color.FromRgb(89, 100, 94) : HighlightBorder = Color.FromRgb(122, 135, 128) : HoverBorder = Color.FromRgb(169, 181, 174)
                Case 2 : NormalBorder = Color.FromRgb(168, 180, 174) : HighlightBorder = Color.FromRgb(196, 206, 202) : HoverBorder = Color.FromRgb(221, 229, 225)
                Case 3 : NormalBorder = Color.FromRgb(242, 245, 243) : HighlightBorder = Color.FromRgb(255, 255, 255) : HoverBorder = Color.FromRgb(255, 255, 255)
                Case 4 : NormalBorder = Color.FromRgb(79, 168, 126) : HighlightBorder = Color.FromRgb(98, 185, 143) : HoverBorder = Color.FromRgb(127, 199, 165)
                Case 5 : NormalBorder = Color.FromArgb(0, 255, 255, 255) : HighlightBorder = Color.FromArgb(0, 255, 255, 255) : HoverBorder = Color.FromArgb(0, 255, 255, 255)
                Case Else
                    NormalBorder = CType(Color1, Color)
                    HighlightBorder = CType(Color2, Color)
                    HoverBorder = CType(Color3, Color)
            End Select
            Application.Current.Resources("ColorBrushButtonBorderNormal") = New SolidColorBrush(NormalBorder)
            Application.Current.Resources("ColorBrushButtonBorderHighlight") = New SolidColorBrush(HighlightBorder)
            Application.Current.Resources("ColorBrushButtonBorderHover") = New SolidColorBrush(HoverBorder)
            Application.Current.Resources("ColorBrushButtonText") = New SolidColorBrush(PrimaryTextColor())
            Dim NormalBackground As Color, HoverBackground As Color
            Select Case Settings.Get(Of Integer)("UiButtonBackground")
                Case 2 : NormalBackground = Color.FromArgb(165, 50, 60, 55) : HoverBackground = Color.FromArgb(190, 65, 78, 71)
                Case 3 : NormalBackground = Color.FromArgb(150, 180, 190, 185) : HoverBackground = Color.FromArgb(180, 200, 210, 205)
                Case 4 : NormalBackground = Color.FromArgb(120, 79, 168, 126) : HoverBackground = Color.FromArgb(160, 98, 185, 143)
                Case 5 : NormalBackground = Color.FromArgb(140, 255, 255, 255) : HoverBackground = Color.FromArgb(180, 255, 255, 255)
                Case 0
                    NormalBackground = If(DarkMode, Color.FromArgb(100, 40, 51, 46), Color.FromArgb(110, 255, 255, 255))
                    HoverBackground = If(DarkMode, Color.FromArgb(150, 60, 78, 69), Color.FromArgb(170, 255, 255, 255))
                Case Else : NormalBackground = Color.FromArgb(0, 255, 255, 255) : HoverBackground = Color.FromArgb(45, 255, 255, 255)
            End Select
            Application.Current.Resources("ColorBrushButtonBackground") = New SolidColorBrush(NormalBackground)
            Application.Current.Resources("ColorBrushButtonBackgroundHover") = New SolidColorBrush(HoverBackground)
            Dim TipAlpha = Math.Max(0, Math.Min(1000, Settings.Get(Of Integer)("UiTooltipOpacity"))) * 255 \ 1000
            Dim TipBackground As Color
            Dim TipForeground As Color
            Dim TipBorder As Color
            If DarkMode Then
                TipBackground = Color.FromArgb(TipAlpha, 18, 24, 21)
                TipForeground = Color.FromRgb(246, 249, 247)
                TipBorder = Color.FromArgb(80, 255, 255, 255)
            Else
                TipBackground = Color.FromArgb(TipAlpha, 250, 252, 249)
                TipForeground = Color.FromRgb(32, 40, 36)
                TipBorder = Color.FromArgb(95, 70, 90, 78)
            End If
            Application.Current.Resources("ColorBrushTooltipBackground") = New SolidColorBrush(TipBackground)
            Application.Current.Resources("ColorBrushTooltipText") = New SolidColorBrush(TipForeground)
            Application.Current.Resources("ColorBrushTooltipBorder") = New SolidColorBrush(TipBorder)
            MyHint.RefreshAll()
            MeloongCore.Wpf.ModernTooltipService.SetThemeColors(
                New SolidColorBrush(TipBackground),
                New SolidColorBrush(TipBorder),
                New SolidColorBrush(TipForeground))
            ThemeRefreshMain()
        Catch ex As Exception
            Logger.Error(ex, "刷新主题颜色失败", LogBehavior.Toast)
        End Try
    End Sub
    Private Sub ApplyDarkPalette()
        Color1 = New MyColor(232, 236, 234)
        Color2 = New MyColor(128, 199, 164)
        Color3 = New MyColor(98, 185, 143)
        Color4 = New MyColor(78, 163, 124)
        Color5 = New MyColor(54, 84, 74)
        Color6 = New MyColor(41, 58, 50)
        Color7 = New MyColor(31, 44, 38)
        Color8 = New MyColor(24, 35, 30)
        ColorGray1 = New MyColor(241, 244, 242)
        ColorGray2 = New MyColor(211, 218, 214)
        ColorGray3 = New MyColor(179, 189, 183)
        ColorGray4 = New MyColor(152, 164, 158)
        ColorGray5 = New MyColor(109, 122, 115)
        ColorGray6 = New MyColor(74, 87, 81)
        ColorGray7 = New MyColor(53, 65, 59)
        ColorGray8 = New MyColor(40, 51, 46)
        ColorBg0 = New MyColor(45, 68, 58)
        ColorBg1 = New MyColor(190, Color7)
        ColorSemiTransparent = New MyColor(1, Color8)
    End Sub

    Private Sub ApplyThemePalette(Theme As Integer)
        If Theme < 0 Then Return
        Select Case Theme
            Case 0 : ColorHue = 210 : ColorSat = 85 : ColorLightAdjust = 0 : ColorHueTopbarDelta = 0
            Case 1 : ColorHue = 170 : ColorSat = 70 : ColorLightAdjust = 4 : ColorHueTopbarDelta = 8
            Case 2 : ColorHue = 135 : ColorSat = 65 : ColorLightAdjust = 2 : ColorHueTopbarDelta = 6
            Case 3 : ColorHue = 45 : ColorSat = 85 : ColorLightAdjust = 5 : ColorHueTopbarDelta = 10
            Case 4 : ColorHue = 28 : ColorSat = 45 : ColorLightAdjust = -2 : ColorHueTopbarDelta = 6
            Case 5 : ColorHue = 0 : ColorSat = 0 : ColorLightAdjust = -10 : ColorHueTopbarDelta = 0
            Case 6 : ColorHue = 335 : ColorSat = 70 : ColorLightAdjust = 4 : ColorHueTopbarDelta = 8
            Case 7 : ColorHue = 275 : ColorSat = 65 : ColorLightAdjust = 0 : ColorHueTopbarDelta = 10
            Case 8 : ColorHue = 40 : ColorSat = 65 : ColorLightAdjust = -4 : ColorHueTopbarDelta = 6
            Case 9 : ColorHue = 25 : ColorSat = 85 : ColorLightAdjust = 4 : ColorHueTopbarDelta = 10
            Case 10 : ColorHue = 0 : ColorSat = 85 : ColorLightAdjust = 0 : ColorHueTopbarDelta = 8
            Case 11 : ColorHue = 220 : ColorSat = 100 : ColorLightAdjust = 0 : ColorHueTopbarDelta = 12
            Case 12 : ColorHue = (ColorHue + 37) Mod 360 : ColorSat = 80 : ColorLightAdjust = 2 : ColorHueTopbarDelta = 12
            Case 13 : ColorHue = (ColorHue + 73) Mod 360 : ColorSat = 90 : ColorLightAdjust = 3 : ColorHueTopbarDelta = 12
            Case 14
                ColorHue = Settings.Get(Of Integer)("UiLauncherHue")
                ColorSat = Settings.Get(Of Integer)("UiLauncherSat")
                ColorLightAdjust = Settings.Get(Of Integer)("UiLauncherLight")
                ColorHueTopbarDelta = Settings.Get(Of Integer)("UiLauncherDelta")
        End Select
    End Sub

    Private Function PrimaryTextColor() As Color
        Select Case Settings.Get(Of Integer)("UiTextColor")
            Case 1 : Return Color.FromRgb(20, 24, 28)
            Case 2 : Return Color.FromRgb(245, 248, 246)
            Case 3 : Return Color.FromRgb(196, 205, 201)
            Case 4 : Return Color.FromRgb(142, 214, 176)
            Case 5
                Try
                    Return CType(ColorConverter.ConvertFromString(Settings.Get(Of String)("UiTextColorCustom")), Color)
                Catch
                    Return CType(Color1, Color)
                End Try
            Case Else : Return CType(Color1, Color)
        End Select
    End Function

    Private Sub ApplyTextColors()
        If Application.Current Is Nothing Then Return
        Dim Mode = Settings.Get(Of Integer)("UiTextColor")
        Dim Primary = PrimaryTextColor()
        Dim PrimaryBrush = New SolidColorBrush(Primary)
        Application.Current.Resources("ColorBrush1") = PrimaryBrush
        Application.Current.Resources("ColorBrushButtonText") = PrimaryBrush
        If Mode = 0 Then
            Application.Current.Resources("ColorBrushGray1") = New SolidColorBrush(CType(ColorGray1, Color))
            Application.Current.Resources("ColorBrushGray2") = New SolidColorBrush(CType(ColorGray2, Color))
            Application.Current.Resources("ColorBrushGray3") = New SolidColorBrush(CType(ColorGray3, Color))
            Application.Current.Resources("ColorBrushGray4") = New SolidColorBrush(CType(ColorGray4, Color))
        Else
            Application.Current.Resources("ColorBrushGray1") = New SolidColorBrush(Color.FromArgb(235, Primary.R, Primary.G, Primary.B))
            Application.Current.Resources("ColorBrushGray2") = New SolidColorBrush(Color.FromArgb(205, Primary.R, Primary.G, Primary.B))
            Application.Current.Resources("ColorBrushGray3") = New SolidColorBrush(Color.FromArgb(170, Primary.R, Primary.G, Primary.B))
            Application.Current.Resources("ColorBrushGray4") = New SolidColorBrush(Color.FromArgb(140, Primary.R, Primary.G, Primary.B))
        End If
    End Sub

    Public Sub ApplyFontStyle()
        Try
            If FrmMain Is Nothing Then Return
            Dim Apply As Action =
            Sub()
                Dim FontName As String
                Select Case Settings.Get(Of Integer)("UiFontFamily")
                    Case 1 : FontName = "Microsoft YaHei"
                    Case 2 : FontName = "Segoe UI"
                    Case 3 : FontName = "等线"
                    Case 4 : FontName = "SimSun"
                    Case 5 : FontName = "Resources/#Fusion Pixel 10px Prop zh-Hans"
                    Case 6 : FontName = "Resources/#Monocraft, Resources/#Unifont"
                    Case 7 : FontName = "Resources/#PoxiaoPixel"
                    Case Else : FontName = "Microsoft YaHei UI"
                End Select
                Dim UiFont = New FontFamily(FontName & ", Resources/#PCL English")
                Dim FontOption = Settings.Get(Of Integer)("UiFontFamily")
                Application.Current.Resources("UiFontFamily") = UiFont
                FrmMain.FontFamily = UiFont
                Dim Preload As GlyphTypeface = Nothing
                Dim PreloadTypeface = New Typeface(UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)
                PreloadTypeface.TryGetGlyphTypeface(Preload)
                If FontOption >= 5 Then
                    TextOptions.SetTextRenderingMode(FrmMain, TextRenderingMode.Aliased)
                    TextOptions.SetTextFormattingMode(FrmMain, TextFormattingMode.Display)
                Else
                    TextOptions.SetTextRenderingMode(FrmMain, TextRenderingMode.Auto)
                    TextOptions.SetTextFormattingMode(FrmMain, TextFormattingMode.Ideal)
                End If
                If FrmMain.PanMain IsNot Nothing Then FrmMain.PanMain.LayoutTransform = Nothing
                TextStyleHelper.EnsureInitialized()
                TextStyleHelper.ApplyAll(FrmMain)
                ApplyTextColors()
            End Sub
            If FrmMain.Dispatcher.CheckAccess() Then
                Apply()
            Else
                FrmMain.Dispatcher.Invoke(Apply)
            End If
        Catch ex As Exception
            Logger.Error(ex, "应用界面字体失败")
        End Try
    End Sub

    Public Sub ThemeRefreshMain()
        InitSystemThemeWatcher()
        RunInUi(
        Sub()
            If Not FrmMain.IsLoaded Then Return
            '顶部条背景
            Dim Brush = New LinearGradientBrush With {.EndPoint = New Point(1, 0), .StartPoint = New Point(0, 0)}
            Dim Deltas = ColorHueTopbarDelta.Switch(Function(d) New Integer() {-d, 0, d}, Function(d) d)
            Dim TopDarken = Math.Max(0, Math.Min(40, Settings.Get(Of Integer)("UiLauncherDarken")))
            Brush.GradientStops.Add(New GradientStop With {.Offset = 0, .Color = New MyColor().FromHSL2(ColorHue + Deltas(0), ColorSat, Math.Max(6, 48 + ColorLightAdjust - TopDarken))})
            Brush.GradientStops.Add(New GradientStop With {.Offset = 0.5, .Color = New MyColor().FromHSL2(ColorHue + Deltas(1), ColorSat, Math.Max(8, 54 + ColorLightAdjust - TopDarken))})
            Brush.GradientStops.Add(New GradientStop With {.Offset = 1, .Color = New MyColor().FromHSL2(ColorHue + Deltas(2), ColorSat, Math.Max(6, 48 + ColorLightAdjust - TopDarken))})
            FrmMain.PanTitle.Background = Brush
            FrmMain.PanTitle.Background.Freeze()
            '主页面背景
            If DarkMode Then
                FrmMain.PanForm.Background = New SolidColorBrush(Color.FromArgb(150, 8, 14, 11))
                FrmMain.RectLeftBackground.Fill = New SolidColorBrush(Color.FromArgb(235, 24, 35, 30))
                FrmMain.RectLeftBackground.Opacity = 0.86
            ElseIf ThemeNow = 14 Then
                FrmMain.PanForm.Background = New SolidColorBrush(Color.FromArgb(78, 246, 246, 246))
                FrmMain.RectLeftBackground.Fill = New SolidColorBrush(Color.FromRgb(255, 255, 255))
                FrmMain.RectLeftBackground.Opacity = 0.82
            ElseIf Settings.Get(Of Boolean)("UiBackgroundColorful") Then
                FrmMain.RectLeftBackground.Fill = New SolidColorBrush(Color.FromRgb(255, 255, 255))
                FrmMain.RectLeftBackground.Opacity = 0.82
                Brush = New LinearGradientBrush With {.EndPoint = New Point(0.1, 1), .StartPoint = New Point(0.9, 0)}
                Brush.GradientStops.Add(New GradientStop With {.Offset = -0.1, .Color = New MyColor().FromHSL2(ColorHue - 15, ColorSat * 0.8, 91)})
                Brush.GradientStops.Add(New GradientStop With {.Offset = 0.4, .Color = New MyColor().FromHSL2(ColorHue, ColorSat * 0.8, 91)})
                Brush.GradientStops.Add(New GradientStop With {.Offset = 1.1, .Color = New MyColor().FromHSL2(ColorHue + 15, ColorSat * 0.8, 91)})
                FrmMain.PanForm.Background = Brush
            Else
                FrmMain.RectLeftBackground.Fill = New SolidColorBrush(Color.FromRgb(255, 255, 255))
                FrmMain.RectLeftBackground.Opacity = 0.82
                FrmMain.PanForm.Background = New MyColor(245, 245, 245)
            End If
            FrmMain.PanForm.Background.Freeze()
        End Sub)
    End Sub
    Friend Sub ThemeCheckAll(EffectSetup As Boolean)
    End Sub
    Friend Function ThemeCheckOne(Id As Integer) As Boolean
        Return True
    End Function
    Friend Function ThemeUnlock(Id As Integer, Optional ShowDoubleHint As Boolean = True, Optional UnlockHint As String = Nothing) As Boolean
        Return False
    End Function

#End Region

#Region "更新"

    Friend Sub UpdateCheckByButton()
        Hint("该版本中不包含更新功能……")
    End Sub

    Friend IsUpdateWaitingRestart As Boolean = False
    Public Sub UpdateRestart(TriggerRestartAndByEnd As Boolean)
    End Sub
    Public Sub UpdateReplace(ProcessId As Integer, OldFileName As String, NewFileName As String, TriggerRestart As Boolean)
    End Sub

    ''' <summary>
    ''' 确保 PathTemp/Latest.exe 是最新正式版的 PCL，它会被用于整合包打包。
    ''' 如果不是，则下载一个。
    ''' </summary>
    Friend Sub DownloadLatestPCL(Optional LoaderToSyncProgress As LoaderBase = Nothing)
        '注意：如果要自行实现这个功能，请换用另一个文件路径，以免与官方版本冲突
    End Sub

#End Region

#Region "联网配置"

    ''' <summary>
    ''' 联网获取的配置信息。
    ''' 若获取失败或仍在获取中，可能为 Nothing。
    ''' </summary>
    Public ServerConfig As JObject

    Public ServerLoader As New LoaderTask(Of Integer, Integer)("PCL 配置更新", Sub() Logger.Info("该版本中不包含更新通知功能……"), Priority:=ThreadPriority.BelowNormal) With
        {.ReloadTimeout = 1000 * 60 * 60} '超时 1 小时

#End Region

#Region "赞助等级"

    Public ReadOnly Property CurrentRank As DonationRank
        Get
            Return DonationRank.None
        End Get
    End Property

    Public Sub InputPotatoCode(IsUpdating As Boolean)
    End Sub
    Friend Sub GeneratePotatoCode()
    End Sub

    ''' <summary>
    ''' 获取设备识别码。
    ''' </summary>
    Friend Function GetIdentify() As String
        Return "0000-0000-0000-0000"
    End Function

#End Region

End Module
