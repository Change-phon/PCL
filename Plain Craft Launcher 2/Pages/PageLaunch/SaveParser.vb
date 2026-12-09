Imports System.IO
Imports System.IO.Compression
Imports System.Text

Public Class SaveInfo
    Public Property FolderName As String
    Public Property Name As String
    Public Property GameMode As String
    Public Property McVersion As String
    Public Property LastPlayed As Date
    Public Property Size As Long
    Public Property IsHardcore As Boolean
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

