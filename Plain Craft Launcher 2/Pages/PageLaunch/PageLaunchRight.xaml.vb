Imports System.Windows.Threading
Imports System.Windows.Input

Public Class PageLaunchRight
    Implements IRefreshable, IDispatcherUnhandledException

    Private Sub Init() Handles Me.Loaded
        PanBack.ScrollToHome()
        PanLog.Visibility = ModeDebug.ToVisibility
        '快照版提示
        PanHint.Visibility =
            (BuildType <> BuildTypes.Release AndAlso VersionBranchMain = "Official" AndAlso
             CurrentRank < DonationRank.Rank23 AndAlso Not Settings.Get(Of Boolean)("HintSnapshot")).ToVisibility
        '数据统计
        If Not IsStatsInit Then
            IsStatsInit = True
            AddHandler McInstanceListLoader.LoadingStateChanged, AddressOf RefreshStats
            AddHandler PlayTimeStore.SessionRecorded, AddressOf PlayTimeSessionRecorded
            StatsTimer.Start()
        End If
        PanStats.Visibility = If(Settings.Get(Of Integer)("UiCustomType") = 0, Visibility.Visible, Visibility.Collapsed)
        RefreshStats()
    End Sub

#Region "数据统计"

    Private IsStatsInit As Boolean = False
    Private _StatsInstance As McInstance = Nothing
    Private _AllSaves As New List(Of SaveInfo)
    Private _CachedSaves As List(Of SaveInfo) = Nothing
    Private _CachedSavesPath As String = ""
    Private _SelectedSave As SaveInfo = Nothing
    Private ReadOnly _SizeCache As New Dictionary(Of String, Long)
    Private _ShowAllSaves As Boolean = False
    Private _ShowMoreStats As Boolean = False
    Private WithEvents StatsTimer As New DispatcherTimer With {.Interval = TimeSpan.FromSeconds(1)}

    Private Sub StatsTimer_Tick(sender As Object, e As EventArgs) Handles StatsTimer.Tick
        If Not ReferenceEquals(McInstanceSelected, _StatsInstance) Then RefreshStats()
    End Sub

    Private Sub PlayTimeSessionRecorded(InstanceName As String)
        _CachedSavesPath = ""
        RunInUi(Sub() RefreshStats())
    End Sub

    Private Function GetVersionCount() As Integer
        Try
            Dim Count As Integer = 0
            For Each InstanceList In McInstanceList.Values
                Count += InstanceList.Count
            Next
            If Count > 0 Then Return Count
        Catch
        End Try
        Try
            Return DirectoryUtils.EnumerateDirectories(McFolderSelected & "versions").Count()
        Catch
            Return 0
        End Try
    End Function

    Private Sub RefreshStats()
        If PanStats Is Nothing Then Return
        Dim Instance As McInstance = McInstanceSelected
        _StatsInstance = Instance
        Dim VersionCount As Integer = GetVersionCount()
        If Instance Is Nothing Then
            LabStatsInstance.Text = "当前版本 · 未选择"
            LabStatsPlayTime.Text = "—"
            LabStatsTotalTime.Text = "总游玩 —"
            LabStatsToday.Text = "—"
            LabStatsLastPlayed.Text = "上次 —"
            LabStatsRecent.Text = "—"
            LabStatsLaunches.Text = "—"
            LabStatsAverage.Text = "—"
            LabWeekTotal.Text = ""
            LabStatsVersions.Text = VersionCount.ToString()
            LabStatsMods.Text = "—"
            LabStatsSaves.Text = "—"
            LabStatsSize.Text = "—"
            LabStatsLongest.Text = "—"
            LabStatsCrashes.Text = "0"
            LabSavesTitle.Text = "存档"
            LabMonthTotal.Text = ""
            LabHeatmapSummary.Text = ""
            PanSaves.Children.Clear()
            PanWeekChart.Children.Clear()
            PanMonthChart.Children.Clear()
            PanHeatmap.Children.Clear()
            PanSaveDetail.Visibility = Visibility.Collapsed
            LabNoSaves.Visibility = Visibility.Visible
            BtnSavesMore.Visibility = Visibility.Collapsed
            Return
        End If
        LabStatsInstance.Text = "当前版本 · " & Instance.Name
        RunInThread(
        Sub()
            Dim Sessions = PlayTimeStore.LoadSessions()
            Dim Summary As New PlayTimeSummary()
            Dim CurrentPlay As TimeSpan
            Dim Since As Date = Date.Now.AddDays(-7)
            For Each Session In Sessions
                Summary.Launches += 1
                If Session.EndedAt > Summary.LastEndedAt Then Summary.LastEndedAt = Session.EndedAt
                If Session.Crashed OrElse Session.Duration <= TimeSpan.Zero Then Continue For
                Summary.Total += Session.Duration
                Summary.Count += 1
                If Session.EndedAt >= Since Then
                    Summary.Recent += Session.Duration
                    Summary.RecentCount += 1
                End If
                If String.Equals(Session.InstanceName, Instance.Name, StringComparison.OrdinalIgnoreCase) Then
                    CurrentPlay += Session.Duration
                End If
            Next

            Dim Saves As List(Of SaveInfo)
            If _CachedSaves IsNot Nothing AndAlso String.Equals(_CachedSavesPath, Instance.PathIndie, StringComparison.OrdinalIgnoreCase) Then
                Saves = _CachedSaves
            Else
                Saves = SaveParser.LoadSaves(Instance)
                _CachedSaves = Saves
                _CachedSavesPath = Instance.PathIndie
            End If

            Dim ModCount As Integer = 0
            Try
                ModCount = DirectoryUtils.EnumerateFiles(Instance.PathIndie & "mods").
                    Count(Function(f) f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) OrElse
                                      f.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
            Catch ex As Exception
                Logger.Warn(ex, "统计数据：读取 Mod 数量失败")
            End Try
            Dim Size As Long = 0
            Dim SizeKnown = _SizeCache.TryGetValue(Instance.PathVersion, Size)
            Dim SizeText = If(SizeKnown, StringUtils.FormatByteSize(Size), "计算中…")

            Dim TodayMinutes As Double = 0
            Dim WeekStart = Date.Today.AddDays(-6)
            Dim WeekMinutes(6) As Double
            Dim DailyMinutes As New Dictionary(Of Date, Double)
            Dim Longest As TimeSpan
            Dim Crashes As Integer = 0
            For Each Session In Sessions
                If Session.Crashed Then
                    Crashes += 1
                    Continue For
                End If
                If Session.Duration <= TimeSpan.Zero Then Continue For
                If Not String.Equals(Session.InstanceName, Instance.Name, StringComparison.OrdinalIgnoreCase) Then Continue For
                If Session.Duration > Longest Then Longest = Session.Duration
                AddSessionToDaily(DailyMinutes, Session.StartedAt, Session.EndedAt)
            Next
            TodayMinutes = 0
            Dim TodayValue As Double = 0
            If DailyMinutes.TryGetValue(Date.Today, TodayValue) Then TodayMinutes = TodayValue
            For i = 0 To 6
                Dim DayValue As Double = 0
                If DailyMinutes.TryGetValue(WeekStart.AddDays(i), DayValue) Then WeekMinutes(i) = DayValue
            Next
            Dim WeekTotal = WeekMinutes.Sum()
            Dim Average = If(Summary.Count > 0, TimeSpan.FromTicks(Summary.Total.Ticks \ Summary.Count), TimeSpan.Zero)
            Dim MonthMinutes As Double = 0
            For i = 0 To 29
                Dim Value As Double = 0
                If DailyMinutes.TryGetValue(Date.Today.AddDays(i - 29), Value) Then MonthMinutes += Value
            Next
            Dim HeatmapDays = DailyMinutes.Values.Where(Function(v) v > 0).Count()
            Dim HeatmapTotal = DailyMinutes.Values.Sum()

            RunInUi(
            Sub()
                If Not ReferenceEquals(Instance, _StatsInstance) Then Return
                LabStatsPlayTime.Text = If(CurrentPlay.TotalSeconds >= 1, FormatDuration(CurrentPlay), "暂无记录")
                LabStatsTotalTime.Text = If(Summary.Total > TimeSpan.Zero, "总游玩 " & FormatDuration(Summary.Total), "总游玩 —")
                LabStatsToday.Text = If(TodayMinutes > 0, FormatDuration(TimeSpan.FromMinutes(TodayMinutes)), "—")
                LabStatsLastPlayed.Text = "上次 " & FormatRelative(Summary.LastEndedAt)
                LabStatsRecent.Text = If(Summary.Recent > TimeSpan.Zero, FormatDuration(Summary.Recent), "—")
                LabStatsLaunches.Text = If(Summary.Launches > 0, Summary.Launches & " 次", "—")
                LabStatsAverage.Text = If(Average > TimeSpan.Zero, FormatDuration(Average), "—")
                LabWeekTotal.Text = If(WeekTotal > 0, "近 7 天 " & FormatDuration(TimeSpan.FromMinutes(WeekTotal)), "近 7 天暂无记录")
                LabMonthTotal.Text = If(MonthMinutes > 0, "共 " & FormatDuration(TimeSpan.FromMinutes(MonthMinutes)), "暂无记录")
                LabHeatmapSummary.Text = If(HeatmapTotal > 0, $"{HeatmapDays} 天 · 共 " & FormatDuration(TimeSpan.FromMinutes(HeatmapTotal)), "暂无记录")
                LabStatsVersions.Text = VersionCount.ToString()
                LabStatsMods.Text = ModCount.ToString()
                LabStatsSaves.Text = Saves.Count.ToString()
                LabStatsSize.Text = SizeText
                LabStatsLongest.Text = If(Longest > TimeSpan.Zero, FormatDuration(Longest), "—")
                LabStatsCrashes.Text = Crashes.ToString()
                _AllSaves = Saves
                LabSavesTitle.Text = If(Saves.Count > 0, $"存档 · {Saves.Count}", "存档")
                RenderWeekChart(WeekStart, WeekMinutes)
                RenderMonthChart(DailyMinutes)
                RenderHeatmap(DailyMinutes)
                RenderSaves()
            End Sub)

            If Not SizeKnown Then
                Try
                    For Each FileItem In DirectoryUtils.EnumerateFiles(Instance.PathVersion, True)
                        Try
                            Size += New FileInfo(FileItem).Length
                        Catch
                        End Try
                    Next
                    _SizeCache(Instance.PathVersion) = Size
                    Dim FinalSize = Size
                    RunInUi(
                    Sub()
                        If ReferenceEquals(Instance, _StatsInstance) Then
                            LabStatsSize.Text = StringUtils.FormatByteSize(FinalSize)
                        End If
                    End Sub)
                Catch ex As Exception
                    Logger.Warn(ex, "统计数据：读取版本目录大小失败")
                End Try
            End If
        End Sub)
    End Sub

    Private Sub RenderWeekChart(WeekStart As Date, Minutes() As Double)
        PanWeekChart.Children.Clear()
        Dim Root As New Grid()
        For i = 0 To 6
            Root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Next
        Dim MaxValue = Math.Max(1.0, Minutes.Max())
        For i = 0 To 6
            Dim Cell As New Grid With {.Margin = New Thickness(3, 0, 3, 0)}
            Cell.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(46)})
            Cell.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            Dim Track As New Border With {.CornerRadius = New CornerRadius(3), .VerticalAlignment = VerticalAlignment.Stretch, .Opacity = 0.45}
            Track.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
            Cell.Children.Add(Track)

            Dim Bar As New Border With {
                .CornerRadius = New CornerRadius(3),
                .VerticalAlignment = VerticalAlignment.Bottom,
                .Margin = New Thickness(5, 0, 5, 0),
                .Height = Math.Max(3, 40 * Minutes(i) / MaxValue)
            }
            Bar.SetResourceReference(Border.BackgroundProperty, If(i = 6, "ColorBrush3", "ColorBrush4"))
            Bar.ToolTip = WeekStart.AddDays(i).ToString("MM-dd") & " · " & FormatDuration(TimeSpan.FromMinutes(Minutes(i)))
            Grid.SetRow(Bar, 0)
            Cell.Children.Add(Bar)

            Dim DayLabel As New TextBlock With {
                .Text = WeekStart.AddDays(i).ToString("dd"),
                .FontSize = 9,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .Margin = New Thickness(0, 3, 0, 0)
            }
            DayLabel.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
            Grid.SetRow(DayLabel, 1)
            Cell.Children.Add(DayLabel)

            Grid.SetColumn(Cell, i)
            Root.Children.Add(Cell)
        Next
        PanWeekChart.Children.Add(Root)
    End Sub

    Private Sub AddSessionToDaily(Daily As Dictionary(Of Date, Double), StartTime As Date, EndTime As Date)
        If StartTime = Date.MinValue OrElse EndTime <= StartTime Then Return
        Dim Cursor = StartTime
        Do
            Dim DayEnd = Cursor.Date.AddDays(1)
            Dim SegmentEnd = If(EndTime < DayEnd, EndTime, DayEnd)
            Dim Minutes = (SegmentEnd - Cursor).TotalMinutes
            If Minutes > 0 Then
                Dim OldValue As Double = 0
                Daily.TryGetValue(Cursor.Date, OldValue)
                Daily(Cursor.Date) = OldValue + Minutes
            End If
            Cursor = DayEnd
        Loop While Cursor < EndTime
    End Sub

    Private Sub RenderMonthChart(Daily As Dictionary(Of Date, Double))
        PanMonthChart.Children.Clear()
        Dim Root As New Grid()
        For i = 0 To 29
            Root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        Next
        Dim Values(29) As Double
        Dim MaxValue As Double = 1
        For i = 0 To 29
            Dim Value As Double = 0
            Dim Day = Date.Today.AddDays(i - 29)
            If Daily.TryGetValue(Day, Value) Then Values(i) = Value
            If Values(i) > MaxValue Then MaxValue = Values(i)
        Next
        For i = 0 To 29
            Dim Cell As New Grid With {.Margin = New Thickness(1, 0, 1, 0)}
            Cell.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(62)})
            Cell.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            Dim Track As New Border With {.CornerRadius = New CornerRadius(2), .Opacity = 0.55}
            Track.SetResourceReference(Border.BackgroundProperty, "ColorBrush6")
            Cell.Children.Add(Track)

            Dim Bar As New Border With {
                .CornerRadius = New CornerRadius(2),
                .VerticalAlignment = VerticalAlignment.Bottom,
                .Margin = New Thickness(2, 0, 2, 0),
                .Height = Math.Max(3, 58 * Values(i) / MaxValue)
            }
            Bar.SetResourceReference(Border.BackgroundProperty, If(Values(i) > 0, "ColorBrush4", "ColorBrush7"))
            Bar.ToolTip = Date.Today.AddDays(i - 29).ToString("MM-dd") & " · " & FormatDuration(TimeSpan.FromMinutes(Values(i)))
            Cell.Children.Add(Bar)

            Grid.SetColumn(Cell, i)
            Root.Children.Add(Cell)
        Next
        PanMonthChart.Children.Add(Root)
    End Sub

    Private UpdatingHeatmapBar As Boolean
    Private Sub UpdateHeatmapBar()
        If PanHeatmapScroll Is Nothing OrElse PanHeatmapBar Is Nothing Then Return
        UpdatingHeatmapBar = True
        Try
            Dim MaxScroll = Math.Max(0, PanHeatmapScroll.ScrollableWidth)
            PanHeatmapBar.Maximum = Math.Max(1, MaxScroll)
            PanHeatmapBar.ViewportSize = Math.Max(1, PanHeatmapScroll.ViewportWidth)
            PanHeatmapBar.Value = Math.Max(0, Math.Min(MaxScroll, PanHeatmapScroll.HorizontalOffset))
            PanHeatmapBar.IsEnabled = MaxScroll > 0
        Finally
            UpdatingHeatmapBar = False
        End Try
    End Sub

    Private Sub PanHeatmapScroll_ScrollChanged(sender As Object, e As ScrollChangedEventArgs) Handles PanHeatmapScroll.ScrollChanged
        UpdateHeatmapBar()
    End Sub

    Private Sub PanHeatmapScroll_SizeChanged(sender As Object, e As SizeChangedEventArgs) Handles PanHeatmapScroll.SizeChanged
        UpdateHeatmapBar()
    End Sub

    Private Sub PanHeatmapBar_ValueChanged(sender As Object, e As RoutedPropertyChangedEventArgs(Of Double)) Handles PanHeatmapBar.ValueChanged
        If UpdatingHeatmapBar OrElse PanHeatmapScroll Is Nothing Then Return
        PanHeatmapScroll.ScrollToHorizontalOffset(e.NewValue)
    End Sub

    Private Sub RenderHeatmap(Daily As Dictionary(Of Date, Double))
        PanHeatmap.Children.Clear()
        Dim EndDate = Date.Today
        Dim StartDate = EndDate.AddDays(-364)
        Dim FirstSunday = StartDate.AddDays(-CInt(StartDate.DayOfWeek))
        Dim Weeks = CInt(Math.Floor((EndDate - FirstSunday).TotalDays / 7)) + 1
        Dim Root As New Grid With {.HorizontalAlignment = HorizontalAlignment.Left}
        Root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(22)})
        For i = 0 To Weeks - 1
            Root.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(12)})
        Next
        Root.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(16)})
        For i = 0 To 6
            Root.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(13)})
        Next

        For Each WeekdayInfo In {Tuple.Create(2, "一"), Tuple.Create(4, "三"), Tuple.Create(6, "五")}
            Dim Label As New TextBlock With {
                .Text = WeekdayInfo.Item2, .FontSize = 8,
                .HorizontalAlignment = HorizontalAlignment.Right, .Margin = New Thickness(0, 0, 4, 0),
                .VerticalAlignment = VerticalAlignment.Center
            }
            Label.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3")
            Grid.SetColumn(Label, 0)
            Grid.SetRow(Label, WeekdayInfo.Item1)
            Root.Children.Add(Label)
        Next

        Dim LastMonth As Integer = -1
        For Week = 0 To Weeks - 1
            Dim WeekDate = FirstSunday.AddDays(Week * 7)
            If WeekDate > EndDate Then Continue For
            If WeekDate.Month <> LastMonth AndAlso (Week = 0 OrElse WeekDate.Day <= 7) Then
                Dim MonthLabel As New TextBlock With {
                    .Text = WeekDate.ToString("M月"), .FontSize = 8,
                    .Margin = New Thickness(0, 0, 0, 2), .VerticalAlignment = VerticalAlignment.Center
                }
                MonthLabel.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3")
                Grid.SetColumn(MonthLabel, Week + 1)
                Grid.SetColumnSpan(MonthLabel, Math.Min(4, Weeks - Week))
                Grid.SetRow(MonthLabel, 0)
                Root.Children.Add(MonthLabel)
                LastMonth = WeekDate.Month
            End If
        Next

        For Week = 0 To Weeks - 1
            For DayIndex = 0 To 6
                Dim Day = FirstSunday.AddDays(Week * 7 + DayIndex)
                If Day < StartDate OrElse Day > EndDate Then Continue For
                Dim Value As Double = 0
                Daily.TryGetValue(Day, Value)
                Dim Cell As New Border With {
                    .Width = 10, .Height = 10, .CornerRadius = New CornerRadius(2),
                    .Margin = New Thickness(1), .BorderThickness = New Thickness(0.5),
                    .ToolTip = Day.ToString("yyyy-MM-dd") & " · " & FormatDuration(TimeSpan.FromMinutes(Value))
                }
                Cell.SetResourceReference(Border.BorderBrushProperty, "ColorBrush7")
                If Value <= 0 Then
                    Cell.SetResourceReference(Border.BackgroundProperty, "ColorBrush6")
                    Cell.Opacity = 0.85
                ElseIf Value < 30 Then
                    Cell.SetResourceReference(Border.BackgroundProperty, "ColorBrush5")
                    Cell.Opacity = 0.6
                ElseIf Value < 90 Then
                    Cell.SetResourceReference(Border.BackgroundProperty, "ColorBrush4")
                    Cell.Opacity = 0.75
                Else
                    Cell.SetResourceReference(Border.BackgroundProperty, "ColorBrush4")
                    Cell.Opacity = 1
                End If
                Grid.SetColumn(Cell, Week + 1)
                Grid.SetRow(Cell, DayIndex + 1)
                Root.Children.Add(Cell)
            Next
        Next
        PanHeatmap.Width = 22 + Weeks * 12
        PanHeatmap.Height = 16 + 7 * 13
        PanHeatmap.Children.Add(Root)
        Dispatcher.BeginInvoke(Sub() UpdateHeatmapBar())
    End Sub

    Private Sub RenderSaves()
        PanSaves.Children.Clear()
        If _AllSaves.Count = 0 Then
            _SelectedSave = Nothing
            PanSaveDetail.Visibility = Visibility.Collapsed
            LabNoSaves.Visibility = Visibility.Visible
            BtnSavesMore.Visibility = Visibility.Collapsed
            Return
        End If
        LabNoSaves.Visibility = Visibility.Collapsed
        If _SelectedSave Is Nothing OrElse Not _AllSaves.Any(Function(s) s.FolderName = _SelectedSave.FolderName) Then
            _SelectedSave = _AllSaves.First()
        End If
        Dim ShowCount = If(_ShowAllSaves, _AllSaves.Count, Math.Min(3, _AllSaves.Count))
        For i = 0 To ShowCount - 1
            Dim Save = _AllSaves(i)
            Dim Row As New Border With {
                .CornerRadius = New CornerRadius(5),
                .BorderThickness = New Thickness(1),
                .Padding = New Thickness(9, 7, 10, 7),
                .Margin = New Thickness(0, 0, 0, 6)
            }
            Row.SetResourceReference(Border.BackgroundProperty, "ColorBrush8")
            Row.SetResourceReference(Border.BorderBrushProperty, If(String.Equals(_SelectedSave?.FolderName, Save.FolderName, StringComparison.OrdinalIgnoreCase), "ColorBrush3", "ColorBrush7"))

            Dim Body As New Grid()
            Body.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(25)})
            Body.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            Body.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

            Dim Badge As New Border With {
                .Width = 21, .Height = 21, .CornerRadius = New CornerRadius(10.5),
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, 7, 0)
            }
            Badge.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
            Dim BadgeText As New TextBlock With {
                .Text = (i + 1).ToString(), .FontSize = 9, .FontWeight = FontWeights.Bold,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center
            }
            BadgeText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3")
            Badge.Child = BadgeText
            Grid.SetColumn(Badge, 0)
            Body.Children.Add(Badge)

            Dim InfoPanel As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center}
            Dim NameText As New TextBlock With {
                .Text = Save.Name, .FontWeight = FontWeights.Bold, .FontSize = 12,
                .TextTrimming = TextTrimming.CharacterEllipsis
            }
            NameText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1")
            Dim InfoText As New TextBlock With {
                .Text = $"{Save.GameMode} · {Save.McVersion} · {FormatRelative(Save.LastPlayed)}" &
                        If(Save.IsHardcore, " · 极限", ""),
                .FontSize = 10, .Margin = New Thickness(0, 2, 0, 0),
                .TextTrimming = TextTrimming.CharacterEllipsis
            }
            InfoText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
            InfoPanel.Children.Add(NameText)
            InfoPanel.Children.Add(InfoText)
            Grid.SetColumn(InfoPanel, 1)
            Body.Children.Add(InfoPanel)

            Dim SizeText As New TextBlock With {
                .Text = StringUtils.FormatByteSize(Save.Size), .FontSize = 10,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(8, 0, 0, 0)
            }
            SizeText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
            Grid.SetColumn(SizeText, 2)
            Body.Children.Add(SizeText)

            Row.Child = Body
            Row.ToolTip = $"{Save.Name}{vbCrLf}{Save.GameMode} · {Save.McVersion}{vbCrLf}{FormatRelative(Save.LastPlayed)} · {StringUtils.FormatByteSize(Save.Size)}"
            Row.Cursor = Cursors.Hand
            AddHandler Row.MouseLeftButtonUp, Sub(sender, e) SelectSave(Save)
            PanSaves.Children.Add(Row)
        Next
        BtnSavesMore.Visibility = If(_AllSaves.Count > 3, Visibility.Visible, Visibility.Collapsed)
        BtnSavesMore.Text = If(_ShowAllSaves, "收起", "展开全部")
        ShowSaveDetail()
    End Sub

    Private Sub SelectSave(Save As SaveInfo)
        _SelectedSave = Save
        RenderSaves()
    End Sub

    Private Sub ShowSaveDetail()
        If _SelectedSave Is Nothing Then
            PanSaveDetail.Visibility = Visibility.Collapsed
            Return
        End If
        Dim Save = _SelectedSave
        PanSaveDetail.Visibility = Visibility.Visible
        LabSaveDetailName.Text = Save.Name
        LabSaveDetailMeta.Text = $"{Save.GameMode} · {Save.McVersion} · {FormatRelative(Save.LastPlayed)} · {StringUtils.FormatByteSize(Save.Size)}"
        LabSavePlayer.Text = If(String.IsNullOrWhiteSpace(Save.PlayerUuid), "", "玩家 " & Save.PlayerUuid.Substring(0, Math.Min(8, Save.PlayerUuid.Length)))
        LabSavePlayTime.Text = If(Save.Stats.PlayTime > TimeSpan.Zero, FormatDuration(Save.Stats.PlayTime), "—")
        LabSaveWalk.Text = FormatDistance(Save.Stats.WalkCm)
        LabSaveJump.Text = FormatCount(Save.Stats.Jump)
        LabSaveDeaths.Text = FormatCount(Save.Stats.Deaths)
        LabSaveMined.Text = FormatCount(Save.Stats.Mined)
        LabSaveKills.Text = FormatCount(Save.Stats.MobKills)

        Dim Total = Math.Max(1, Save.TotalAchievements)
        PanAchievementBar.Maximum = Total
        PanAchievementBar.Value = Math.Min(Save.CompletedAchievements, Total)
        LabSaveAchievementProgress.Text = $"{Save.CompletedAchievements} / {Save.TotalAchievements}"

        PanAchievements.Children.Clear()
        Dim Recent = Save.Achievements.
            Where(Function(a) a.UnlockedAt <> Date.MinValue).
            OrderByDescending(Function(a) a.UnlockedAt).
            Take(4).ToList()
        If Recent.Count = 0 AndAlso Save.Stats.PlayTime = TimeSpan.Zero Then
            LabNoSaveData.Visibility = Visibility.Visible
        Else
            LabNoSaveData.Visibility = Visibility.Collapsed
        End If
        For Each Item In Recent
            Dim Row As New Grid With {.Margin = New Thickness(0, 0, 0, 5)}
            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            Row.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            Dim Title As New TextBlock With {
                .Text = Item.Title, .FontSize = 10,
                .TextTrimming = TextTrimming.CharacterEllipsis
            }
            Title.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush2")
            Dim TimeText As New TextBlock With {
                .Text = Item.UnlockedAt.ToString("MM-dd HH:mm"), .FontSize = 9,
                .Margin = New Thickness(8, 0, 0, 0)
            }
            TimeText.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray4")
            Grid.SetColumn(TimeText, 1)
            Row.Children.Add(Title)
            Row.Children.Add(TimeText)
            PanAchievements.Children.Add(Row)
        Next
    End Sub

    Private Function FormatDistance(Cm As Long) As String
        If Cm <= 0 Then Return "—"
        If Cm >= 100000 Then Return (Cm / 100000.0).ToString("0.0") & " km"
        Return Cm.ToString("N0") & " m"
    End Function

    Private Function FormatCount(Value As Long) As String
        If Value <= 0 Then Return "—"
        Return Value.ToString("N0")
    End Function

    Private Sub BtnSavesMore_Click(sender As Object, e As EventArgs) Handles BtnSavesMore.Click
        _ShowAllSaves = Not _ShowAllSaves
        RenderSaves()
    End Sub

    Private Sub BtnMoreStats_Click(sender As Object, e As EventArgs) Handles BtnMoreStats.Click
        _ShowMoreStats = Not _ShowMoreStats
        PanMoreStats.Visibility = If(_ShowMoreStats, Visibility.Visible, Visibility.Collapsed)
        BtnMoreStats.Text = If(_ShowMoreStats, "收起统计", "更多统计")
    End Sub

    Private Function FormatDuration(Value As TimeSpan) As String
        If Value.TotalHours >= 1 Then Return $"{CInt(Math.Floor(Value.TotalHours))} 小时 {Value.Minutes} 分"
        If Value.TotalMinutes >= 1 Then Return $"{CInt(Math.Floor(Value.TotalMinutes))} 分钟"
        Return "不到 1 分钟"
    End Function

    Private Function FormatRelative(Value As Date) As String
        If Value <= Date.MinValue OrElse Value.Year < 2000 Then Return "—"
        Return StringUtils.FormatTimeSpan(Value - Date.Now, False)
    End Function

#End Region

#Region "主页"

    ''' <summary>
    ''' 刷新主页。
    ''' </summary>
    Private Sub Refresh() Handles Me.Loaded
        RunInThread(
        Sub()
            Try
                SyncLock RefreshLock
                    RefreshReal()
                End SyncLock
            Catch ex As Exception
                Logger.Error(ex, "加载 PCL 主页自定义信息失败", If(ModeDebug, LogBehavior.Alert, LogBehavior.Toast))
            End Try
        End Sub)
    End Sub
    Private Sub RefreshReal()
        Dim Content As String = Nothing, Url As String = Nothing
        Select Case Settings.Get(Of Integer)("UiCustomType")
            Case 1
                '加载本地文件
                Logger.Info("主页自定义数据来源：本地文件")
                Content = FileUtils.TryReadAsString(Paths.Base & "PCL\Custom.xaml")
            Case 2
                '联网下载
                Url = Settings.Get(Of String)("UiCustomNet")
            Case 3
                '预设
                Select Case Settings.Get(Of Integer)("UiCustomPreset")
                    Case 0
                        Logger.Info("主页预设：你知道吗")
                        Content = "
                            <local:MyCard Title=""你知道吗？"" Margin=""0,0,0,15"">
                                <TextBlock Margin=""25,38,23,15"" FontSize=""13.5"" IsHitTestVisible=""False"" Text=""{hint}"" TextWrapping=""Wrap"" Foreground=""{DynamicResource ColorBrush1}"" />
                                <local:MyIconButton Height=""22"" Width=""22"" Margin=""9"" VerticalAlignment=""Top"" HorizontalAlignment=""Right"" 
                                    EventType=""刷新主页"" EventData=""/""
                                    Logo=""M512.0 838.3c-80.2 0-153.4-29.3-210.2-77.4l75.5-75.5c11.5-11.5 25.8-22.0 25.8-37.0a27.2 27.2 0 0 0-27.1-27.1H104.0c-27.1 0-27.1 23.9-27.1 27.1v271.9a27.1 27.1 0 0 0 27.1 27.1c15.0 0 27.8-16.6 42.5-31.2l77.9-77.9c76.6 67.7 177.1 108.9 287.4 108.9 221.7 0 404.5-166.0 431.2-380.6h-109.8c-25.9 154.2-159.7 271.9-321.3 271.9zM919.9 76.6c-15.0 0-27.8 16.6-42.5 31.3L799.5 185.8c-76.5-67.7-177.1-108.9-287.4-108.9-221.8 0-404.5 166.1-431.3 380.6H190.6c25.9-154.2 159.7-271.9 321.4-271.9 80.2 0 153.4 29.3 210.1 77.4l-75.5 75.5c-11.6 11.5-25.8 22.0-25.8 37.1a27.2 27.2 0 0 0 27.1 27.1h271.9c27.1 0 27.1-23.9 27.1-27.1V103.8a27.1 27.1 0 0 0-27.1-27.1z"" />
                            </local:MyCard>"
                    Case 1
                        Logger.Info("主页预设：回声洞")
                        Content = "
                            <local:MyCard Title=""回声洞"" Margin=""0,0,0,15"">
                                <TextBlock Margin=""25,38,23,15"" FontSize=""13.5"" IsHitTestVisible=""False"" Text=""{cave}"" TextWrapping=""Wrap"" Foreground=""{DynamicResource ColorBrush1}"" />
                                <local:MyIconButton Height=""22"" Width=""22"" Margin=""9"" VerticalAlignment=""Top"" HorizontalAlignment=""Right"" 
                                    EventType=""刷新主页"" EventData=""/""
                                    Logo=""M512.0 838.3c-80.2 0-153.4-29.3-210.2-77.4l75.5-75.5c11.5-11.5 25.8-22.0 25.8-37.0a27.2 27.2 0 0 0-27.1-27.1H104.0c-27.1 0-27.1 23.9-27.1 27.1v271.9a27.1 27.1 0 0 0 27.1 27.1c15.0 0 27.8-16.6 42.5-31.2l77.9-77.9c76.6 67.7 177.1 108.9 287.4 108.9 221.7 0 404.5-166.0 431.2-380.6h-109.8c-25.9 154.2-159.7 271.9-321.3 271.9zM919.9 76.6c-15.0 0-27.8 16.6-42.5 31.3L799.5 185.8c-76.5-67.7-177.1-108.9-287.4-108.9-221.8 0-404.5 166.1-431.3 380.6H190.6c25.9-154.2 159.7-271.9 321.4-271.9 80.2 0 153.4 29.3 210.1 77.4l-75.5 75.5c-11.6 11.5-25.8 22.0-25.8 37.1a27.2 27.2 0 0 0 27.1 27.1h271.9c27.1 0 27.1-23.9 27.1-27.1V103.8a27.1 27.1 0 0 0-27.1-27.1z"" />
                            </local:MyCard>"
                    Case 2
                        Logger.Info("主页预设：Minecraft 新闻")
                        Url = "https://mcnews.meloong.com"
                    Case 3
                        Logger.Info("主页预设：简单主页")
                        Url = "https://pclhomeplazaoss.lingyunawa.top:26994/d/Homepages/MFn233/Custom.xaml"
                    Case 4
                        Logger.Info("主页预设：每日整合包推荐")
                        Url = "https://pclsub.sodamc.com/"
                    Case 5
                        Logger.Info("主页预设：Minecraft 皮肤推荐")
                        Url = "https://forgepixel.com/pcl_sub_file"
                    Case 6
                        Logger.Info("主页预设：OpenBMCLAPI 仪表盘 Lite")
                        Url = "https://pcl-bmcl.milu.ink/"
                    Case 7
                        Logger.Info("主页预设：主页市场")
                        Url = "https://pclhomeplazaoss.lingyunawa.top:26994/p/Homepages/Homepage.Market/Custom.xaml"
                    Case 8
                        Logger.Info("主页预设：更新日志")
                        Url = "https://pclhomeplazaoss.lingyunawa.top:26994/d/Homepages/Joker2184/UpdateHomepage.xaml"
                    Case 9
                        Logger.Info("主页预设：PCL 新功能说明书")
                        Url = "https://raw.gitcode.com/WForst-Breeze/WhatsNewPCL/raw/main/Custom.xaml"
                    Case 10
                        Logger.Info("主页预设：OpenMCIM Dashboard")
                        Url = "https://files.mcimirror.top/PCL"
                    Case 11
                        Logger.Info("主页预设：杂志主页")
                        Url = "http://118.195.192.193:26995/d/magazine-homepage-pcl/Custom.xaml"
                    Case 12
                        Logger.Info("主页预设：PCL GitHub 仪表盘")
                        Url = "https://ddf.pcl-community.top/Custom.xaml"
                    Case 13
                        Logger.Info("主页预设：PCL 更新摘要")
                        Url = "https://raw.gitcode.com/ENC_Euphony/PCL-AI-Summary-HomePage/raw/master/Custom.xaml"
                    Case 14
                        Logger.Info("主页预设：今日新闻热点")
                        Url = "https://pcl.wyc-w.top/index.xaml"
                    Case 15
                        Logger.Info("主页预设：Minecraft 芝士站")
                        Url = "https://www.xxag.top/mkss"
                    Case 16
                        Logger.Info("主页预设：整合包推荐引擎")
                        Url = "https://qawsedrftgyhujiko.fun/pcl2/Custom.xaml"
                    Case 17
                        Logger.Info("Bangumi 番剧主页")
                        Url = "https://bangumi.p.kaphia.qzz.io"
                    Case 18
                        Logger.Info("Bilibili 热门")
                        Url = "https://bilibili.p.kaphia.qzz.io"
                    Case 19
                        Logger.Info("Music 云音乐热门")
                        Url = "https://cloudmusic.p.kaphia.qzz.io"
                End Select
        End Select
        '联网下载
        If Not String.IsNullOrWhiteSpace(Url) Then
            If Url = Settings.Get(Of String)("CacheSavedPageUrl") AndAlso FileUtils.Exists(PathTemp & "Cache\Custom.xaml") Then
                '缓存可用
                Logger.Info("主页自定义数据来源：联网缓存文件")
                Content = FileUtils.TryReadAsString(PathTemp & "Cache\Custom.xaml")
                '后台更新缓存
                OnlineLoader.Start((Url, False))
            Else
                '缓存不可用
                Logger.Info("主页自定义数据来源：联网全新下载")
                Hint("正在加载主页……")
                RunInUiWait(Sub() LoadContent(Nothing)) '在加载结束前清空页面
                Settings.Set("CacheSavedPageVersion", "")
                OnlineLoader.Start((Url, True)) '下载完成后将会再次触发更新
                Return
            End If
        End If
        '同步到 UI
        RunInUi(Sub() LoadContent(Content))
    End Sub
    Private RefreshLock As New Object

    '联网获取主页文件
    Private OnlineLoader As New LoaderTask(Of (Address As String, ShouldRefresh As Boolean), Integer)("下载主页", AddressOf OnlineLoaderSub) With {.ReloadTimeout = 10 * 60 * 1000}
    Private Sub OnlineLoaderSub(Task As LoaderTask(Of (Address As String, ShouldRefresh As Boolean), Integer))
        Dim Address As String = Task.Input.Address '#3721 中连续触发两次导致内容变化
        Dim ShouldRefresh As Boolean = Task.Input.ShouldRefresh
        Try
            '替换自定义变量与设置
            Address = ArgumentReplace(Address, AddressOf WebUtility.HtmlEncode)
            '获取版本校验地址
            Dim VersionAddress As String
            If Address.Contains(".xaml") Then
                VersionAddress = Address.Replace(".xaml", ".xaml.ini")
            Else
                VersionAddress = Address.BeforeFirst("?")
                If Not VersionAddress.EndsWithF("/") Then VersionAddress += "/"
                VersionAddress += "version"
                If Address.Contains("?") Then VersionAddress += "?" & Address.AfterFirst("?")
            End If
            '校验版本
            Dim Version As String = ""
            Try
                Version = NetRequestByClientRetry(VersionAddress)
                If Version.Length > 1000 Then Throw New Exception($"获取的主页版本过长（{Version.Length} 字符）")
                Dim CurrentVersion As String = Settings.Get(Of String)("CacheSavedPageVersion")
                If Version <> "" AndAlso CurrentVersion <> "" AndAlso Version = CurrentVersion Then
                    Logger.Info($"当前缓存的主页已为最新，当前版本：{Version}，检查源：{VersionAddress}")
                    Return
                End If
                Logger.Info($"需要下载联网主页，当前版本：{Version}，检查源：{VersionAddress}")
            Catch exx As Exception
                Logger.Warn(exx, $"联网获取主页版本失败")
                Logger.Info($"无法检查联网主页版本，将直接下载，检查源：{VersionAddress}")
            End Try
            '实际下载
            Dim FileContent As String = NetRequestByClientRetry(Address)
            Logger.Info($"已联网下载主页，内容长度：{FileContent.Length}，来源：{Address}")
            Settings.Set("CacheSavedPageUrl", Address)
            Settings.Set("CacheSavedPageVersion", Version)
            FileUtils.Write(PathTemp & "Cache\Custom.xaml", FileContent)
            '若内容变更则要求刷新
            If LoadedContentHash <> FileContent.GetStableHashCode() AndAlso ShouldRefresh Then Refresh()
        Catch ex As Exception
            Logger.Error(ex, $"下载主页失败（{Address}）", If(ModeDebug, LogBehavior.Alert, LogBehavior.Toast))
        End Try
    End Sub

    ''' <summary>
    ''' 立即强制刷新主页。
    ''' 必须在 UI 线程调用。
    ''' </summary>
    Public Sub ForceRefresh() Implements IRefreshable.Refresh
        Logger.Info("要求强制刷新主页")
        ClearCache()
        '实际的刷新
        If FrmMain.PageCurrent.Page = FormMain.PageType.Launch Then
            PanBack.ScrollToHome()
            Refresh()
        Else
            FrmMain.PageChange(FormMain.PageType.Launch)
        End If
    End Sub

    ''' <summary>
    ''' 清空主页缓存信息。
    ''' </summary>
    Private Sub ClearCache()
        LoadedContentHash = Nothing
        OnlineLoader.Input = ("", True)
        Settings.Set("CacheSavedPageUrl", "")
        Settings.Set("CacheSavedPageVersion", "")
        Logger.Info("已清空主页缓存")
    End Sub

    ''' <summary>
    ''' 从文本内容中加载主页。
    ''' 必须在 UI 线程调用。
    ''' </summary>
    Private Sub LoadContent(Content As String)
        Try
            SyncLock LoadContentLock
                '如果加载目标内容一致则不加载
                Dim Hash = If(Content, "").GetStableHashCode()
                If Hash = LoadedContentHash Then Return
                LoadedContentHash = Hash
                '实际加载内容
                PanCustom.Children.Clear()
                If String.IsNullOrWhiteSpace(Content) Then
                    Logger.Info($"实例化：清空主页 UI，来源为空")
                    Return
                End If
                Dim LoadStartTime As Date = Date.Now
                '修改时应同时修改 PageOtherHelpDetail.Init
                Content = ArgumentReplace(Content, AddressOf StringUtils.XmlEscape)
                Do While Content.Contains("xmlns")
                    Content = Content.RegexReplace("xmlns[^""']*(""|')[^""']*(""|')", "").Replace("xmlns", "") '禁止声明命名空间
                Loop
                Content = "<StackPanel xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:sys=""clr-namespace:System;assembly=mscorlib"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" xmlns:local=""clr-namespace:PCL;assembly=Plain Craft Launcher 2"" xmlns:core=""clr-namespace:MeloongCore;assembly=MeloongCore"" xmlns:corewpf=""clr-namespace:MeloongCore.Wpf;assembly=MeloongCore.Wpf"">" & Content & "</StackPanel>"
                Logger.Info($"实例化：加载主页 UI 开始，最终内容长度：{Content.Count}")
                PanCustom.Children.Add(GetObjectFromXML(Content))
                '加载计时
                Dim LoadCostTime = (Date.Now - LoadStartTime).Milliseconds
                Logger.Info($"实例化：加载主页 UI 完成，耗时 {LoadCostTime}ms")
                If LoadCostTime > 3000 Then Hint($"主页加载过于缓慢（花费了 {Math.Round(LoadCostTime / 1000, 1)} 秒），请向主页作者反馈此问题，或暂时停止使用该主页")
            End SyncLock
        Catch ex As Exception
            Logger.Warn(ex, $"加载失败的主页内容：{vbCrLf}{Content}")
            OnLoadContentFailed(ex)
        End Try
    End Sub
    ''' <summary>
    ''' 加载主页失败时调用。
    ''' </summary>
    Private Sub OnLoadContentFailed(ex As Exception)
        If ModeDebug OrElse Settings.Get(Of Integer)("UiCustomType") = 1 Then
            Logger.Warn(ex, "加载主页失败")
            If MyMsgBox(If(TypeOf ex Is UnauthorizedAccessException, ex.Message, $"主页内容编写有误，请根据下列错误信息进行检查：{vbCrLf}{ex.GetDisplay(False)}"),
                        "加载主页失败", "重试", "取消") = 1 Then ForceRefresh()
        Else
            Logger.Error(ex, "加载主页失败", LogBehavior.Toast)
        End If
    End Sub
    ''' <summary>
    ''' 捕获主页在 Measure 和 Arrange 阶段抛出的异常。
    ''' </summary>
    Private Sub DispatcherUnhandledException(sender As Object, e As DispatcherUnhandledExceptionEventArgs) Implements IDispatcherUnhandledException.DispatcherUnhandledException
        If TypeOf e.Exception IsNot Markup.XamlParseException Then Return
        e.Handled = True
        LoadContent(Nothing)
        OnLoadContentFailed(e.Exception)
    End Sub

    Private LoadedContentHash As ULong? = Nothing
    Private LoadContentLock As New Object

#End Region

End Class
