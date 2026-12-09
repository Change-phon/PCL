Imports System.IO
Imports System.Net
Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Public Class PageOtherTest

    Private Shared ReadOnly CaveMessages As String() = {
        "今天也要开开心心地启动游戏呀。",
        "据说把 PCL 放在固态硬盘里，启动会更快。",
        "如果你看到了这句话，说明回声洞还在正常工作。",
        "不要熬夜，明天还要继续冒险呢。",
        "遇到崩溃先看日志，别急着重装。",
        "整合包不是越多越好，稳定才是。"
    }

    Private Shared ReadOnly RandomHints As String() = {
        "你知道吗？PCL 的启动动画其实可以点掉。",
        "定期清理 logs 和 crash-reports 能省下一点空间。",
        "给游戏分配太多内存，反而可能让 GC 卡顿。",
        "记得备份存档，尤其是准备装新 Mod 的时候。"
    }

    Public Sub New()
        InitializeComponent()
        TextDownloadFolder.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
    End Sub

    Public Shared Sub StartCustomDownload(Url As String, FileName As String, Optional Folder As String = Nothing)
        Try
            If String.IsNullOrWhiteSpace(Url) Then
                Hint("下载地址不能为空。", HintType.Red)
                Return
            End If
            If String.IsNullOrWhiteSpace(FileName) Then FileName = Path.GetFileName(New Uri(Url).AbsolutePath)
            If String.IsNullOrWhiteSpace(FileName) Then FileName = "PCL-Download.bin"
            If String.IsNullOrWhiteSpace(Folder) Then Folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            Directory.CreateDirectory(Folder)
            Dim Target = Path.Combine(Folder, Path.GetFileName(FileName))
            Hint("开始下载：" & FileName, HintType.Green)
            RunInNewThread(
                Sub()
                    Try
                        Using Client As New WebClient()
                            Client.DownloadFile(Url, Target)
                        End Using
                        RunInUi(Sub() Hint("下载完成：" & Target, HintType.Green))
                    Catch ex As Exception
                        RunInUi(Sub() Hint("下载失败：" & ex.Message, HintType.Red))
                    End Try
                End Sub, "CustomDownload")
        Catch ex As Exception
            Hint("下载失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub Jrrp()
        Dim Seed = (Date.Today.ToString("yyyyMMdd") & ModSecret.GetIdentify()).GetHashCode()
        Dim Score = Math.Abs(Seed) Mod 101
        Dim Text As String
        If Score >= 90 Then
            Text = "欧皇附体！今天适合抽卡。"
        ElseIf Score >= 70 Then
            Text = "运气不错，适合开新存档。"
        ElseIf Score >= 40 Then
            Text = "普普通通，稳稳当当。"
        Else
            Text = "今天适合备份存档，别碰硬核模式。"
        End If
        Dim ResultType As HintType = If(Score >= 70, HintType.Green, HintType.Blue)
        Dim ResultText = "今日人品：" & Score & "/100 · " & Text
        Hint(ResultText, ResultType)
        If FrmOtherTest IsNot Nothing Then FrmOtherTest.LabJrrp.Text = ResultText
    End Sub

    Public Shared Sub RubbishClear()
        Try
            If McInstanceSelected Is Nothing Then
                Hint("请先选择一个游戏版本。", HintType.Red)
                Return
            End If
            Dim Count = 0
            For Each Folder In {
                Path.Combine(McInstanceSelected.PathIndie, "logs"),
                Path.Combine(McInstanceSelected.PathIndie, "crash-reports"),
                Path.Combine(McInstanceSelected.PathVersion, "logs"),
                Path.Combine(McInstanceSelected.PathVersion, "crash-reports")}
                If Directory.Exists(Folder) Then
                    For Each FilePath In Directory.GetFiles(Folder)
                        Try
                            System.IO.File.Delete(FilePath)
                            Count += 1
                        Catch
                        End Try
                    Next
                End If
            Next
            Hint($"已清理 {Count} 个日志/崩溃文件。", HintType.Green)
        Catch ex As Exception
            Hint("清理失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub MemoryOptimize(ShowHint As Boolean)
        MemoryOptimizeInternal(ShowHint)
    End Sub

    Public Shared Sub MemoryOptimizeInternal(ShowHint As Boolean)
        Try
            If ShowHint AndAlso Not WindowsUtils.HasAdminRole() Then
                Dim FreedK = RunAsAdmin("--memory")
                If FreedK > 0 Then
                    Hint($"内存优化完成，可用内存增加约 {FreedK / 1024:0.0} MB。", HintType.Green)
                Else
                    Hint("内存优化完成；可回收内存较少，或未授予管理员权限。", HintType.Green)
                End If
                Return
            End If
            Dim Before = My.Computer.Info.AvailablePhysicalMemory
            GC.Collect()
            GC.WaitForPendingFinalizers()
            GC.Collect()
            EmptyWorkingSet(Process.GetCurrentProcess().Handle)
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1)
            EmptyAllProcesses()
            PurgeSystemMemory()
            Dim After = My.Computer.Info.AvailablePhysicalMemory
            Dim Freed = Math.Max(0, CDbl(After) - CDbl(Before))
            If ShowHint Then
                If Freed > 0 Then
                    Hint($"内存优化完成，可用内存增加约 {Freed / 1024 / 1024:0.0} MB。", HintType.Green)
                Else
                    Hint("内存优化完成；系统可回收内存较少。", HintType.Green)
                End If
            End If
        Catch ex As Exception
            If ShowHint Then Hint("内存优化失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Shared Function EmptyAllProcesses() As Integer
        Dim Count = 0
        For Each Proc In Process.GetProcesses()
            Try
                If EmptyWorkingSet(Proc.Handle) Then Count += 1
            Catch
            Finally
                Proc.Dispose()
            End Try
        Next
        Return Count
    End Function

    Private Shared Sub PurgeSystemMemory()
        EnablePrivilege(13) ' SeProfileSingleProcessPrivilege
        EnablePrivilege(5)  ' SeIncreaseQuotaPrivilege
        MemoryListOperation(2) ' EmptyWorkingSets
        MemoryListOperation(3) ' FlushModifiedList
        MemoryListOperation(4) ' PurgeStandbyList
        MemoryListOperation(5) ' PurgeLowPriorityStandbyList
        FlushFileCache()
        RegistryReconciliation()
        CombinePhysicalMemory()
    End Sub

    Private Shared Sub MemoryListOperation(InfoValue As Integer)
        Dim Value = InfoValue
        Dim Handle = GCHandle.Alloc(Value, GCHandleType.Pinned)
        Try
            NtSetSystemInformation(80, Handle.AddrOfPinnedObject(), 4)
        Catch
        Finally
            If Handle.IsAllocated Then Handle.Free()
        End Try
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure SystemFileCacheInformation
        Public CurrentSize As UIntPtr
        Public PeakSize As UIntPtr
        Public PageFaultCount As UIntPtr
        Public MinimumWorkingSet As UIntPtr
        Public MaximumWorkingSet As UIntPtr
        Public CurrentSizeIncludingTransitionInPages As UIntPtr
        Public PeakSizeIncludingTransitionInPages As UIntPtr
        Public TransitionRePurposeCount As UIntPtr
        Public Flags As UIntPtr
    End Structure

    Private Shared Sub FlushFileCache()
        Dim Info As New SystemFileCacheInformation With {
            .MinimumWorkingSet = New UIntPtr(UInteger.MaxValue),
            .MaximumWorkingSet = New UIntPtr(UInteger.MaxValue)
        }
        Dim Handle = GCHandle.Alloc(Info, GCHandleType.Pinned)
        Try
            NtSetSystemInformation(81, Handle.AddrOfPinnedObject(), CUInt(Marshal.SizeOf(Info)))
        Catch
        Finally
            If Handle.IsAllocated Then Handle.Free()
        End Try
    End Sub

    Private Shared Sub RegistryReconciliation()
        Try
            NtSetSystemInformation(155, IntPtr.Zero, 0)
        Catch
        End Try
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure MemoryCombineInformationEx
        Public Handle As IntPtr
        Public PagesCombined As UIntPtr
        Public Flags As UInteger
    End Structure

    Private Shared Sub CombinePhysicalMemory()
        Dim Info As New MemoryCombineInformationEx()
        Dim Handle = GCHandle.Alloc(Info, GCHandleType.Pinned)
        Try
            NtSetSystemInformation(130, Handle.AddrOfPinnedObject(), CUInt(Marshal.SizeOf(Info)))
        Catch
        Finally
            If Handle.IsAllocated Then Handle.Free()
        End Try
    End Sub

    <DllImport("psapi.dll")>
    Private Shared Function EmptyWorkingSet(hProcess As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function SetProcessWorkingSetSize(hProcess As IntPtr, dwMinimumWorkingSetSize As Integer, dwMaximumWorkingSetSize As Integer) As Boolean
    End Function

    <DllImport("ntdll.dll")>
    Private Shared Function NtSetSystemInformation(InfoClass As Integer, Info As IntPtr, Length As UInteger) As UInteger
    End Function

    <DllImport("ntdll.dll")>
    Private Shared Function RtlAdjustPrivilege(Privilege As UInteger,
                                               <MarshalAs(UnmanagedType.U1)> Enable As Boolean,
                                               <MarshalAs(UnmanagedType.U1)> CurrentThread As Boolean,
                                               ByRef Enabled As Byte) As UInteger
    End Function

    Private Shared Sub EnablePrivilege(Privilege As UInteger)
        Dim Enabled As Byte
        Try
            RtlAdjustPrivilege(Privilege, True, False, Enabled)
        Catch
        End Try
    End Sub

    Public Shared Function GetRandomCave() As String
        Return CaveMessages(New Random().Next(CaveMessages.Length))
    End Function

    Public Shared Function GetRandomHint() As String
        Return RandomHints(New Random().Next(RandomHints.Length))
    End Function

    Public Shared Function GetRandomPresetHint() As String
        Return GetRandomHint()
    End Function

    Private Sub BtnJrrp_Click(sender As Object, e As MouseButtonEventArgs)
        Jrrp()
    End Sub

    Private Sub BtnMemory_Click(sender As Object, e As MouseButtonEventArgs)
        MemoryOptimize(True)
    End Sub

    Private Sub BtnRubbish_Click(sender As Object, e As MouseButtonEventArgs)
        RunInNewThread(Sub() RubbishClear(), "RubbishClear")
    End Sub

    Private Sub BtnDont_Click(sender As Object, e As MouseButtonEventArgs)
        MyMsgBox("都说了千万别点……" & vbCrLf & "不过既然点了，那就祝你今天游戏不崩。", "千万别点")
    End Sub

    Private Sub PanCave_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
        LabCave.Text = GetRandomCave()
    End Sub

    Private Sub BtnChooseFolder_Click(sender As Object, e As MouseButtonEventArgs)
        Using Dialog As New FolderBrowserDialog()
            Dialog.Description = "选择保存文件夹"
            If Dialog.ShowDialog() = DialogResult.OK Then TextDownloadFolder.Text = Dialog.SelectedPath
        End Using
    End Sub

    Private Sub BtnDownload_Click(sender As Object, e As MouseButtonEventArgs)
        StartCustomDownload(TextDownloadUrl.Text, TextDownloadName.Text, TextDownloadFolder.Text)
    End Sub

    Private Sub BtnOpenFolder_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            Directory.CreateDirectory(TextDownloadFolder.Text)
            OpenExplorer(TextDownloadFolder.Text)
        Catch ex As Exception
            Hint("无法打开文件夹：" & ex.Message, HintType.Red)
        End Try
    End Sub

End Class
