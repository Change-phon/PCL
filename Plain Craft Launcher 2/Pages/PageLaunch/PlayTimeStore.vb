Imports System.IO
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

''' <summary>
''' 记录 Minecraft 会话时长，数据保存在 %APPDATA%\PCL\PlayTime.json。
''' 仅统计本构建开始记录之后的会话；旧版 PCL 没有时长数据。
''' </summary>
Public Class PlayTimeSession
    Public Property InstanceName As String
    Public Property StartedAt As Date
    Public Property EndedAt As Date
    Public Property Duration As TimeSpan
    Public Property Crashed As Boolean
End Class

Public Class PlayTimeSummary
    Public Property Total As TimeSpan
    Public Property Recent As TimeSpan
    Public Property RecentCount As Integer
    Public Property Count As Integer
    Public Property Launches As Integer
    Public Property LastEndedAt As Date
End Class

Public Module PlayTimeStore

    Public Event SessionRecorded(InstanceName As String)

    Private ReadOnly StoreLock As New Object
    Public ReadOnly Property PlayTimeFilePath As String = Path.Combine(Paths.AppDataThenName, "PlayTime.json")

    Public Function LoadSessions() As List(Of PlayTimeSession)
        SyncLock StoreLock
            Return LoadInternal()
        End SyncLock
    End Function

    Public Sub RecordSession(Instance As McInstance, StartTime As Date, EndTime As Date, Crashed As Boolean)
        If Instance Is Nothing Then Return
        Dim Duration As TimeSpan = EndTime - StartTime
        If Duration.TotalSeconds < 5 Then Return
        SyncLock StoreLock
            Try
                Dim Root As JObject = LoadRoot()
                Dim Sessions = TryCast(Root("sessions"), JArray)
                If Sessions Is Nothing Then
                    Sessions = New JArray()
                    Root("sessions") = Sessions
                End If
                Sessions.Add(New JObject From {
                    {"instance", Instance.Name},
                    {"start", StartTime.ToString("o")},
                    {"end", EndTime.ToString("o")},
                    {"durationSeconds", CInt(Duration.TotalSeconds)},
                    {"crashed", Crashed}
                })
                Directory.CreateDirectory(Path.GetDirectoryName(PlayTimeFilePath))
                FileUtils.Write(PlayTimeFilePath, Root.ToString(Formatting.Indented))
            Catch ex As Exception
                Logger.Warn(ex, "记录游戏时长失败")
            End Try
        End SyncLock
        RaiseEvent SessionRecorded(Instance.Name)
    End Sub

    Public Function Summarize() As PlayTimeSummary
        Dim Result As New PlayTimeSummary()
        Dim Since As Date = Date.Now.AddDays(-7)
        For Each Session In LoadSessions()
            Result.Launches += 1
            If Session.EndedAt > Result.LastEndedAt Then Result.LastEndedAt = Session.EndedAt
            If Session.Duration <= TimeSpan.Zero Then Continue For
            '崩溃会话可能是启动失败，不计入游玩时长
            If Session.Crashed Then Continue For
            Result.Total += Session.Duration
            Result.Count += 1
            If Session.EndedAt >= Since Then
                Result.Recent += Session.Duration
                Result.RecentCount += 1
            End If
        Next
        Return Result
    End Function

    Public Function SummarizeInstance(InstanceName As String) As TimeSpan
        Dim Result As TimeSpan
        For Each Session In LoadSessions()
            If Session.Crashed Then Continue For
            If String.Equals(Session.InstanceName, InstanceName, StringComparison.OrdinalIgnoreCase) Then Result += Session.Duration
        Next
        Return Result
    End Function

    Private Function LoadRoot() As JObject
        If Not FileUtils.Exists(PlayTimeFilePath) Then Return New JObject From {{"schema", 1}, {"sessions", New JArray()}}
        Dim Text As String = FileUtils.ReadAsString(PlayTimeFilePath)
        If String.IsNullOrWhiteSpace(Text) Then Return New JObject From {{"schema", 1}, {"sessions", New JArray()}}
        Dim Root = TryCast(Text.DeserializeJson(), JObject)
        If Root Is Nothing Then Throw New FormatException("游戏时长数据不是 JSON 对象")
        If Root("sessions") Is Nothing Then Root("sessions") = New JArray()
        Return Root
    End Function

    Private Function LoadInternal() As List(Of PlayTimeSession)
        Dim Result As New List(Of PlayTimeSession)
        Try
            Dim Root = LoadRoot()
            For Each Token In CType(Root("sessions"), JArray)
                Try
                    Dim Item = CType(Token, JObject)
                    Dim StartTime = Date.Parse(Item("start").ToString())
                    Dim EndTime = Date.Parse(Item("end").ToString())
                    Dim Duration As TimeSpan
                    If Item("durationSeconds") IsNot Nothing Then
                        Duration = TimeSpan.FromSeconds(Item("durationSeconds").ToObject(Of Double)())
                    Else
                        Duration = EndTime - StartTime
                    End If
                    Dim CrashedValue As Boolean = False
                    If Item("crashed") IsNot Nothing Then CrashedValue = Item("crashed").ToObject(Of Boolean)()
                    Result.Add(New PlayTimeSession With {
                        .InstanceName = If(Item("instance") IsNot Nothing, Item("instance").ToString(), ""),
                        .StartedAt = StartTime,
                        .EndedAt = EndTime,
                        .Duration = Duration,
                        .Crashed = CrashedValue
                    })
                Catch
                    '跳过损坏的单条记录，不影响其他会话
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"读取游戏时长数据失败：{PlayTimeFilePath}")
        End Try
        Return Result
    End Function

End Module



