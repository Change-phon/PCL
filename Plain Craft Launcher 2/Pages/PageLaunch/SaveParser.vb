Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports Newtonsoft.Json.Linq

Public Class SaveInfo
    Public Property FolderName As String
    Public Property Name As String
    Public Property GameMode As String
    Public Property McVersion As String
    Public Property LastPlayed As Date
    Public Property Size As Long
    Public Property IsHardcore As Boolean
    Public Property PlayerUuid As String
    Public Property Stats As New SaveStats()
    Public Property Achievements As New List(Of AchievementInfo)
    Public Property CompletedAchievements As Integer
    Public Property TotalAchievements As Integer
End Class

Public Class SaveStats
    Public Property PlayTime As TimeSpan
    Public Property WalkCm As Long
    Public Property Jump As Long
    Public Property Deaths As Long
    Public Property MobKills As Long
    Public Property PlayerKills As Long
    Public Property DamageDealt As Long
    Public Property Mined As Long
End Class

Public Class AchievementInfo
    Public Property Id As String
    Public Property Title As String
    Public Property UnlockedAt As Date
    Public Property Done As Boolean
End Class

''' <summary>
''' 读取 saves 文件夹下的 level.dat，解析存档名称、模式、版本和最后游玩时间。
''' 只读取 NBT 中需要的字段，不依赖外部库。
''' </summary>
Public Module SaveParser

    Public Function LoadSaves(Instance As McInstance) As List(Of SaveInfo)
        Dim Result As New List(Of SaveInfo)
        If Instance Is Nothing Then Return Result
        Try
            Dim SaveRoot As String = Instance.PathIndie & "saves"
            If Not DirectoryUtils.Exists(SaveRoot) Then Return Result
            For Each Folder In DirectoryUtils.EnumerateDirectories(SaveRoot)
                Dim Info As New SaveInfo With {
                    .FolderName = Path.GetFileName(Folder),
                    .Name = Path.GetFileName(Folder),
                    .LastPlayed = Directory.GetLastWriteTime(Folder),
                    .GameMode = "未知",
                    .McVersion = "未知"
                }
                Try
                    Dim LevelFile As String = Path.Combine(Folder, "level.dat")
                    If FileUtils.Exists(LevelFile) Then
                        Dim Data = ReadLevelDat(LevelFile)
                        If Data IsNot Nothing Then ApplyLevelData(Info, Data)
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, $"解析存档 level.dat 失败：{Folder}")
                End Try
                If Info.McVersion = "未知" AndAlso Instance.Version IsNot Nothing Then
                    Info.McVersion = Instance.Version.VanillaName
                End If
                Try
                    ApplyPlayersData(Info, Folder)
                Catch ex As Exception
                    Logger.Warn(ex, $"解析存档玩家数据失败：{Folder}")
                End Try
                Try
                    For Each FileItem In DirectoryUtils.EnumerateFiles(Folder, True)
                        Try
                            Info.Size += New FileInfo(FileItem).Length
                        Catch
                        End Try
                    Next
                Catch
                End Try
                Result.Add(Info)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取存档列表失败")
        End Try
        Return Result.OrderByDescending(Function(s) s.LastPlayed).ToList()
    End Function

    Private Sub ApplyLevelData(Info As SaveInfo, Data As Dictionary(Of String, Object))
        Dim LevelName = GetString(Data, "LevelName")
        If Not String.IsNullOrWhiteSpace(LevelName) Then Info.Name = LevelName
        Dim GameType = GetInt(Data, "GameType", 0)
        Dim ModeName As String
        Select Case GameType
            Case 0 : ModeName = "生存"
            Case 1 : ModeName = "创造"
            Case 2 : ModeName = "冒险"
            Case 3 : ModeName = "旁观"
            Case Else : ModeName = "未知"
        End Select
        Info.IsHardcore = GetBool(Data, "Hardcore")
        Info.GameMode = If(Info.IsHardcore, "极限 ", "") & ModeName
        Dim LastPlayed = GetLong(Data, "LastPlayed", 0)
        If LastPlayed > 0 Then
            Try
                Info.LastPlayed = DateTimeOffset.FromUnixTimeMilliseconds(LastPlayed).LocalDateTime
            Catch
            End Try
        End If
        Dim VersionToken As Object = Nothing
        If Data.ContainsKey("Version") Then VersionToken = Data("Version")
        Dim VersionData = TryCast(VersionToken, Dictionary(Of String, Object))
        If VersionData IsNot Nothing Then
            Dim VersionName = GetString(VersionData, "Name")
            If Not String.IsNullOrWhiteSpace(VersionName) Then Info.McVersion = VersionName
        End If
    End Sub

    Private Sub ApplyPlayersData(Info As SaveInfo, SaveFolder As String)
        Dim StatsRoot = FindDataFolder(SaveFolder, "stats")
        Dim AdvancementsRoot = FindDataFolder(SaveFolder, "advancements")
        If StatsRoot Is Nothing AndAlso AdvancementsRoot Is Nothing Then Return

        Dim Uuids As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If StatsRoot IsNot Nothing Then
            For Each FileItem In DirectoryUtils.EnumerateFiles(StatsRoot)
                Uuids.Add(Path.GetFileNameWithoutExtension(FileItem))
            Next
        End If
        If AdvancementsRoot IsNot Nothing Then
            For Each FileItem In DirectoryUtils.EnumerateFiles(AdvancementsRoot)
                Uuids.Add(Path.GetFileNameWithoutExtension(FileItem))
            Next
        End If
        If Uuids.Count = 0 Then Return

        Dim BestUuid As String = Nothing
        Dim BestPlay As Long = -1
        For Each Uuid In Uuids
            Dim StatsFile = FindPlayerFile(StatsRoot, Uuid)
            If StatsFile Is Nothing Then Continue For
            Try
                Dim J = JObject.Parse(FileUtils.ReadAsString(StatsFile))
                Dim Custom = TryCast(J("stats")?("minecraft:custom"), JObject)
                Dim Ticks = GetLongToken(Custom, "minecraft:play_time")
                If Ticks > BestPlay Then
                    BestPlay = Ticks
                    BestUuid = Uuid
                End If
            Catch
            End Try
        Next
        If BestUuid Is Nothing Then BestUuid = Uuids.First()
        Info.PlayerUuid = BestUuid

        Dim PlayerStatsFile = FindPlayerFile(StatsRoot, BestUuid)
        If PlayerStatsFile IsNot Nothing Then
            Try
                Dim J = JObject.Parse(FileUtils.ReadAsString(PlayerStatsFile))
                Dim Stats = TryCast(J("stats"), JObject)
                If Stats IsNot Nothing Then
                    Dim Custom = TryCast(Stats("minecraft:custom"), JObject)
                    If Custom IsNot Nothing Then
                        Info.Stats.PlayTime = TimeSpan.FromSeconds(GetLongToken(Custom, "minecraft:play_time") / 20.0)
                        Info.Stats.WalkCm = GetLongToken(Custom, "minecraft:walk_one_cm")
                        Info.Stats.Jump = GetLongToken(Custom, "minecraft:jump")
                        Info.Stats.Deaths = GetLongToken(Custom, "minecraft:deaths")
                        Info.Stats.MobKills = GetLongToken(Custom, "minecraft:mob_kills")
                        Info.Stats.PlayerKills = GetLongToken(Custom, "minecraft:player_kills")
                        Info.Stats.DamageDealt = GetLongToken(Custom, "minecraft:damage_dealt")
                    End If
                    Dim Mined = TryCast(Stats("minecraft:mined"), JObject)
                    If Mined IsNot Nothing Then
                        For Each Prop In Mined.Properties()
                            Info.Stats.Mined += GetLongToken(Mined, Prop.Name)
                        Next
                    End If
                End If
            Catch ex As Exception
                Logger.Warn(ex, $"解析玩家统计失败：{PlayerStatsFile}")
            End Try
        End If

        Dim PlayerAdvFile = FindPlayerFile(AdvancementsRoot, BestUuid)
        If PlayerAdvFile IsNot Nothing Then
            Try
                Dim J = JObject.Parse(FileUtils.ReadAsString(PlayerAdvFile))
                For Each Prop In J.Properties()
                    Dim Id = Prop.Name
                    If IsRecipeAdvancement(Id) Then Continue For
                    Info.TotalAchievements += 1
                    Dim Item = TryCast(Prop.Value, JObject)
                    If Item Is Nothing Then Continue For
                    Dim Done As Boolean = False
                    Try
                        Done = Item("done") IsNot Nothing AndAlso Item("done").ToObject(Of Boolean)()
                    Catch
                    End Try
                    Dim UnlockedAt = Date.MinValue
                    Dim Criteria = TryCast(Item("criteria"), JObject)
                    If Criteria IsNot Nothing Then
                        For Each Criterion In Criteria.Properties()
                            Dim Parsed = ParseGameTime(Criterion.Value?.ToString())
                            If Parsed <> Date.MinValue AndAlso (UnlockedAt = Date.MinValue OrElse Parsed < UnlockedAt) Then
                                UnlockedAt = Parsed
                            End If
                        Next
                    End If
                    If Done Then Info.CompletedAchievements += 1
                    If Done OrElse UnlockedAt <> Date.MinValue Then
                        Info.Achievements.Add(New AchievementInfo With {
                            .Id = Id,
                            .Title = HumanizeAdvancement(Id),
                            .Done = Done,
                            .UnlockedAt = UnlockedAt
                        })
                    End If
                Next
                Info.Achievements = Info.Achievements.
                    OrderByDescending(Function(a) a.UnlockedAt).
                    ThenBy(Function(a) a.Title).
                    ToList()
            Catch ex As Exception
                Logger.Warn(ex, $"解析玩家进度失败：{PlayerAdvFile}")
            End Try
        End If
    End Sub

    Private Function FindDataFolder(SaveFolder As String, Name As String) As String
        Dim PlayerFolder = Path.Combine(SaveFolder, "players", Name)
        If DirectoryUtils.Exists(PlayerFolder) Then Return PlayerFolder
        Dim RootFolder = Path.Combine(SaveFolder, Name)
        If DirectoryUtils.Exists(RootFolder) Then Return RootFolder
        Return Nothing
    End Function

    Private Function FindPlayerFile(Root As String, Uuid As String) As String
        If Root Is Nothing Then Return Nothing
        Dim FileItem = Path.Combine(Root, Uuid & ".json")
        If FileUtils.Exists(FileItem) Then Return FileItem
        Return DirectoryUtils.EnumerateFiles(Root).
            FirstOrDefault(Function(f) String.Equals(Path.GetFileNameWithoutExtension(f), Uuid, StringComparison.OrdinalIgnoreCase))
    End Function

    Private Function GetLongToken(Obj As JObject, Key As String) As Long
        If Obj Is Nothing Then Return 0
        Dim Token = Obj(Key)
        If Token Is Nothing Then Return 0
        Try
            Return Token.ToObject(Of Long)()
        Catch
            Return 0
        End Try
    End Function

    Private Function IsRecipeAdvancement(Id As String) As Boolean
        If String.IsNullOrWhiteSpace(Id) Then Return True
        Return Id.Contains("/recipes/") OrElse Id.Contains(":recipes/")
    End Function

    Private Function ParseGameTime(Value As String) As Date
        If String.IsNullOrWhiteSpace(Value) Then Return Date.MinValue
        Dim TextValue = Value.Trim()
        '部分模组写成 +0800，DateTimeOffset 需要 +08:00
        If TextValue.Length >= 5 Then
            Dim Tail = TextValue.Substring(TextValue.Length - 5)
            If (Tail.StartsWith("+") OrElse Tail.StartsWith("-")) AndAlso Not Tail.Contains(":") Then
                TextValue = TextValue.Substring(0, TextValue.Length - 5) & Tail.Substring(0, 3) & ":" & Tail.Substring(3, 2)
            End If
        End If
        Dim Result As DateTimeOffset
        If DateTimeOffset.TryParse(TextValue, Nothing, Globalization.DateTimeStyles.AssumeLocal, Result) Then
            Return Result.LocalDateTime
        End If
        Dim LocalResult As Date
        If Date.TryParse(TextValue, LocalResult) Then Return LocalResult
        Return Date.MinValue
    End Function

    Private Function HumanizeAdvancement(Id As String) As String
        Dim Name = Id
        Dim Colon = Name.IndexOf(":"c)
        If Colon >= 0 AndAlso Colon < Name.Length - 1 Then Name = Name.Substring(Colon + 1)
        Name = Name.Replace("/", " · ").Replace("_", " ")
        Return Name
    End Function

    Private Function ReadLevelDat(FilePath As String) As Dictionary(Of String, Object)
        Using Stream As New FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Using Gzip As New GZipStream(Stream, CompressionMode.Decompress)
                Using Reader As New BinaryReader(Gzip, Encoding.UTF8)
                    Dim RootType As Byte = Reader.ReadByte()
                    If RootType <> 10 Then Return Nothing
                    ReadString(Reader) '根节点名称
                    Return TryCast(ReadPayload(Reader, RootType), Dictionary(Of String, Object))
                End Using
            End Using
        End Using
    End Function

    Private Function ReadPayload(Reader As BinaryReader, Type As Byte) As Object
        Select Case Type
            Case 1 : Return Reader.ReadSByte()
            Case 2 : Return ReadInt16BE(Reader)
            Case 3 : Return ReadInt32BE(Reader)
            Case 4 : Return ReadInt64BE(Reader)
            Case 5 : Return ReadSingleBE(Reader)
            Case 6 : Return ReadDoubleBE(Reader)
            Case 7
                Dim Length As Integer = ReadInt32BE(Reader)
                Return Reader.ReadBytes(Length)
            Case 8
                Return ReadString(Reader)
            Case 9
                Dim ElementType As Byte = Reader.ReadByte()
                Dim Length As Integer = ReadInt32BE(Reader)
                Dim List As New List(Of Object)
                For i = 0 To Length - 1
                    List.Add(ReadPayload(Reader, ElementType))
                Next
                Return List
            Case 10
                Dim Dict As New Dictionary(Of String, Object)
                Do
                    Dim ChildType As Byte = Reader.ReadByte()
                    If ChildType = 0 Then Exit Do
                    Dim ChildName As String = ReadString(Reader)
                    Dict(ChildName) = ReadPayload(Reader, ChildType)
                Loop
                Return Dict
            Case 11
                Dim Length As Integer = ReadInt32BE(Reader)
                Dim Values As New List(Of Integer)
                For i = 0 To Length - 1
                    Values.Add(ReadInt32BE(Reader))
                Next
                Return Values
            Case 12
                Dim Length As Integer = ReadInt32BE(Reader)
                Dim Values As New List(Of Long)
                For i = 0 To Length - 1
                    Values.Add(ReadInt64BE(Reader))
                Next
                Return Values
            Case Else
                Throw New NotSupportedException($"不支持的 NBT 类型：{Type}")
        End Select
    End Function

    Private Function ReadString(Reader As BinaryReader) As String
        Dim Length As Integer = ReadUInt16BE(Reader)
        Return Encoding.UTF8.GetString(Reader.ReadBytes(Length))
    End Function

    Private Function ReadUInt16BE(Reader As BinaryReader) As Integer
        Dim B = Reader.ReadBytes(2)
        Return (B(0) << 8) Or B(1)
    End Function

    Private Function ReadInt16BE(Reader As BinaryReader) As Short
        Dim B = Reader.ReadBytes(2)
        Array.Reverse(B)
        Return BitConverter.ToInt16(B, 0)
    End Function

    Private Function ReadInt32BE(Reader As BinaryReader) As Integer
        Dim B = Reader.ReadBytes(4)
        Array.Reverse(B)
        Return BitConverter.ToInt32(B, 0)
    End Function

    Private Function ReadInt64BE(Reader As BinaryReader) As Long
        Dim B = Reader.ReadBytes(8)
        Array.Reverse(B)
        Return BitConverter.ToInt64(B, 0)
    End Function

    Private Function ReadSingleBE(Reader As BinaryReader) As Single
        Dim B = Reader.ReadBytes(4)
        Array.Reverse(B)
        Return BitConverter.ToSingle(B, 0)
    End Function

    Private Function ReadDoubleBE(Reader As BinaryReader) As Double
        Dim B = Reader.ReadBytes(8)
        Array.Reverse(B)
        Return BitConverter.ToDouble(B, 0)
    End Function

    Private Function GetString(Data As Dictionary(Of String, Object), Key As String) As String
        If Data Is Nothing OrElse Not Data.ContainsKey(Key) OrElse Data(Key) Is Nothing Then Return ""
        Return Data(Key).ToString()
    End Function

    Private Function GetInt(Data As Dictionary(Of String, Object), Key As String, Fallback As Integer) As Integer
        Try
            If Data IsNot Nothing AndAlso Data.ContainsKey(Key) Then Return Convert.ToInt32(Data(Key))
        Catch
        End Try
        Return Fallback
    End Function

    Private Function GetLong(Data As Dictionary(Of String, Object), Key As String, Fallback As Long) As Long
        Try
            If Data IsNot Nothing AndAlso Data.ContainsKey(Key) Then Return Convert.ToInt64(Data(Key))
        Catch
        End Try
        Return Fallback
    End Function

    Private Function GetBool(Data As Dictionary(Of String, Object), Key As String) As Boolean
        Try
            If Data IsNot Nothing AndAlso Data.ContainsKey(Key) Then Return Convert.ToBoolean(Data(Key))
        Catch
        End Try
        Return False
    End Function

End Module

