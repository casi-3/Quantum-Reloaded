Imports System.IO
Imports Microsoft.Win32
Imports QBittorrent.Client

Public Class Main

    ' Counter for the timer
    Private TimerCount As Integer = 0

    ' Last valid port captured port from logs or qBittorrent
    Private LastValidPort As Integer = -1

    ' UI Scaling adjustment
    Private LogScalingSet As Boolean = False

    Public Sub New()

        ' This call is required by the designer.
        InitializeComponent()

        ' Add any initialization after the InitializeComponent() call.

    End Sub

    Private Class ApiKeyHandler
        Inherits System.Net.Http.DelegatingHandler

        Private ReadOnly Key As String

        Public Sub New(ByVal pKey As String, ByVal pInner As System.Net.Http.HttpMessageHandler)

            MyBase.New(pInner)
            Key = pKey

        End Sub

        Protected Overrides Function SendAsync(request As System.Net.Http.HttpRequestMessage, cancellationToken As Threading.CancellationToken) As Task(Of System.Net.Http.HttpResponseMessage)

            request.Headers.Authorization = New System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Key)
            Return MyBase.SendAsync(request, cancellationToken)

        End Function

    End Class

    Private Shared Function IsApiKey(ByVal pSecret As String) As Boolean

        Return pSecret IsNot Nothing AndAlso pSecret.StartsWith("qbt_", StringComparison.Ordinal) AndAlso pSecret.Length = 32

    End Function

    Private Function BuildClient(ByVal pHost As String, ByVal pSecret As String) As QBittorrentClient

        Dim Handler As New System.Net.Http.HttpClientHandler()

        If My.Settings.IgnoreCertErrors Then

            Handler.ServerCertificateCustomValidationCallback = System.Net.Http.HttpClientHandler.DangerousAcceptAnyServerCertificateValidator

        End If

        If IsApiKey(pSecret) Then

            Return New QBittorrentClient(New Uri(pHost), New ApiKeyHandler(pSecret, Handler), True)

        End If

        Return New QBittorrentClient(New Uri(pHost), Handler, True)

    End Function

    Private Async Function ConnectAsync(ByVal pHost As String, ByVal pUsername As String, ByVal pSecret As String) As Task(Of QBittorrentClient)

        Dim Client As QBittorrentClient = BuildClient(pHost, pSecret)

        If Not IsApiKey(pSecret) Then

            Await Client.LoginAsync(pUsername, pSecret)

        End If

        Return Client

    End Function

    ' Test connection to qBittorrent
    Private Async Function CheckConnection() As Task

        Try

            ' Clear the log display
            LV_VPNLogFile.Items.Clear()

            ' Open a new connection to qBittorrnet
            Dim Client = Await ConnectAsync(My.Settings.Host, My.Settings.Username, SavedPassword())

            ' Get current preferences
            Dim Prefs = New Preferences()
            Prefs = Await Client.GetPreferencesAsync()

            ' Read current qBittorrent port
            LastValidPort = Prefs.ListenPort

            ' Check logs for updated port
            CheckForChange()

        Catch ex As Exception

            LogOutput("qBittorrent error: " & ex.Message, True, True)

        Finally

            ' Ensure timer is enabled
            TMR_Main.Enabled = True

        End Try

    End Function

    ' Test host, user and pass, save if valid, CheckForChange will start the timer
    Private Async Function TestSaveSettings() As Task

        Try

            ' Open a new connection to qBittorrnet
            Dim Client = Await ConnectAsync(TXT_Host.Text, TXT_Username.Text, TXT_Password.Text)

            ' Get current preferences
            Dim Prefs = New Preferences()
            Prefs = Await Client.GetPreferencesAsync()

            ' Read current qBittorrent port
            LastValidPort = Prefs.ListenPort

            ' If connection doesnt throw an exception then the configuration if good, save settings
            My.Settings.Host = TXT_Host.Text
            SaveCredentials(TXT_Username.Text, TXT_Password.Text)

            LogOutput("Connected to qBittorrent, settings saved!", True, False)

            ' Let the user know connection is successful
            Dim Result As DialogResult = MessageBox.Show("Connected to qBittorrent, settings saved!")

            ' Check logs for updated port, this will also start the timer
            CheckForChange()

        Catch ex As Exception

            LogOutput("qBittorrent error: " & ex.Message, True, True)

            MessageBox.Show("qBittorrent error: " & ex.Message)

        End Try

    End Function

    Private Async Function RunPostUpdateScript(ByVal pPort As Integer) As Task

        Try

            Dim ScriptPath As String = My.Settings.PostUpdateScript

            If String.IsNullOrWhiteSpace(ScriptPath) Then

                Return

            End If

            If Not File.Exists(ScriptPath) Then

                LogOutput("Post-update script not found: " & ScriptPath, True, True)
                Return

            End If

            Dim PSI As New ProcessStartInfo()
            PSI.UseShellExecute = False
            PSI.CreateNoWindow = True
            PSI.WorkingDirectory = Path.GetDirectoryName(ScriptPath)
            PSI.EnvironmentVariables("QUANTUM_PORT") = pPort.ToString()

            If Path.GetExtension(ScriptPath).ToLowerInvariant() = ".ps1" Then

                PSI.FileName = "powershell.exe"
                PSI.Arguments = "-NoProfile -ExecutionPolicy Bypass -File """ & ScriptPath & """ " & pPort

            Else

                PSI.FileName = ScriptPath
                PSI.Arguments = pPort.ToString()

            End If

            Dim Proc As Process = Process.Start(PSI)

            Await Task.WhenAny(Proc.WaitForExitAsync(), Task.Delay(30000))

            If Proc.HasExited Then

                LogOutput("Post-update script finished (exit code " & Proc.ExitCode & ")", True, False)

            Else

                LogOutput("Post-update script started (still running)", True, False)

            End If

        Catch ex As Exception

            LogOutput("Post-update script error: " & ex.Message, True, True)

        End Try

    End Function

    Private Sub UpdatePostScriptButton()

        Try

            If String.IsNullOrWhiteSpace(My.Settings.PostUpdateScript) Then

                BTN_PostScript.Text = "Post-update script (optional)"

            Else

                BTN_PostScript.Text = "Script: " & Path.GetFileName(My.Settings.PostUpdateScript)

            End If

            TT_Main.SetToolTip(BTN_PostScript, My.Settings.PostUpdateScript)

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    Private Sub BTN_PostScript_Click(sender As Object, e As EventArgs) Handles BTN_PostScript.Click

        Try

            If Not String.IsNullOrWhiteSpace(My.Settings.PostUpdateScript) Then

                Dim Choice As DialogResult = MessageBox.Show("A post-update script is set:" & vbCrLf & My.Settings.PostUpdateScript & vbCrLf & vbCrLf & "Yes = choose another, No = remove it, Cancel = keep", "Post-update script", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)

                If Choice = DialogResult.Cancel Then

                    Return

                End If

                If Choice = DialogResult.No Then

                    My.Settings.PostUpdateScript = ""
                    My.Settings.Save()
                    UpdatePostScriptButton()
                    Return

                End If

            End If

            Dim Dialog As New OpenFileDialog()
            Dialog.Title = "Select a script or program to run after the port is updated"
            Dialog.Filter = "Scripts and programs|*.bat;*.cmd;*.ps1;*.exe|All files|*.*"
            Dialog.Multiselect = False

            If Dialog.ShowDialog() = DialogResult.OK Then

                My.Settings.PostUpdateScript = Dialog.FileName
                My.Settings.Save()
                UpdatePostScriptButton()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Pass the pPort param to qBittorrent
    Private Async Function UpdatePort(ByVal pPort As Integer) As Task

        Try

            ' Open a new connection to qBittorrnet
            Dim Client = Await ConnectAsync(My.Settings.Host, My.Settings.Username, SavedPassword())

            ' Push settings to qBittorrnet
            Await Client.SetPreferencesAsync(New Preferences With {.ListenPort = pPort})

            ' If no exception then save the port
            LastValidPort = pPort

            LogOutput("Updated qBittorrent port to " & LastValidPort, True, False)

            Await RunPostUpdateScript(pPort)

        Catch ex As Exception

            LogOutput("qBittorrent error: " & ex.Message, True, True)

        End Try

    End Function

    Private Sub CheckForChange()

        Try

            ' Disable the test/save/update button
            BTN_TestSaveUpdate.Enabled = False

            ' Ensure timer is disabled
            TMR_Main.Enabled = False

            ' Reset the counter
            TimerCount = 0

            ' Reset the progressbar
            PRG_Main.Value = 0

            ' Update UI
            BTN_TestSaveUpdate.Enabled = False
            BTN_TestSaveUpdate.Text = "Reading log file..."

            LogOutput("Reading log file...", False, False)

            ' Clear all exisitng log entries
            LV_VPNLogFile.Items.Clear()

            ' Add dummy entries for column sizing

            ' Date/Time
            Dim HeaderItem As New ListViewItem(LV_VPNLogFile.Columns.Item(0).Text)

            ' Port number
            HeaderItem.SubItems.Add(LV_VPNLogFile.Columns.Item(1).Text)

            ' Valid
            HeaderItem.SubItems.Add(LV_VPNLogFile.Columns.Item(2).Text)

            LV_VPNLogFile.Items.Add(HeaderItem)

            Dim TempValidPort As Integer = -1

            Dim Candidates As List(Of String) = OrderByNewestPortPair(GetCandidateLogPaths(My.Settings.AutoFindLog))

            If Candidates.Count = 0 Then

                LogOutput("Cannot locate ProtonVPN log files", True, False)
                GB_ProtonLog.Text = "ProtonVPN Log Files Output (Parsed)"

            Else

                Dim SuccessPath As String = ""

                For Each Candidate As String In Candidates

                    LV_VPNLogFile.Items.Clear()

                    Dim ItHeader As New ListViewItem(LV_VPNLogFile.Columns.Item(0).Text)
                    ItHeader.SubItems.Add(LV_VPNLogFile.Columns.Item(1).Text)
                    ItHeader.SubItems.Add(LV_VPNLogFile.Columns.Item(2).Text)
                    LV_VPNLogFile.Items.Add(ItHeader)

                    Dim CandidatePort As Integer = ReadLogFile(Candidate)

                    If CandidatePort >= 0 Then

                        TempValidPort = CandidatePort
                        SuccessPath = Candidate
                        Exit For

                    End If

                Next

                If My.Settings.AutoFindLog AndAlso SuccessPath <> "" AndAlso Not String.Equals(My.Settings.FilePath, SuccessPath, StringComparison.OrdinalIgnoreCase) Then

                    My.Settings.FilePath = SuccessPath
                    My.Settings.Save()

                End If

                LV_VPNLogFile.AutoResizeColumns(ColumnHeaderAutoResizeStyle.ColumnContent)

                If LV_VPNLogFile.Items.Count > 0 Then

                    LV_VPNLogFile.Items.RemoveAt(0)

                End If

                If LV_VPNLogFile.Items.Count > 0 Then

                    LV_VPNLogFile.Items(LV_VPNLogFile.Items.Count - 1).EnsureVisible()

                End If

                If TempValidPort >= 0 Then

                    If LastValidPort <> TempValidPort Then

                        Dim DoTask As Task = UpdatePort(TempValidPort)

                    Else

                        LogOutput("Connected to qBittorrent, no changes to port detected", True, False)

                    End If

                Else

                    LogOutput("No valid port information found in logs", True, False)

                End If

                GB_ProtonLog.Text = "ProtonVPN Log Files Output (Parsed) " & DateTime.Now

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        Finally

            ' Update UI
            UpdateSelectButton()
            BTN_TestSaveUpdate.Enabled = True
            UpdateConnectionUI()

            ' Ensure timer is enabled
            TMR_Main.Enabled = True

        End Try

    End Sub

    Private Function ReadLogFile(ByVal pPath As String) As Integer

        Try

            ' Temp port as negative value
            Dim TempPort As Integer = -1

            ' Open file stream as read only
            Dim LogFileSteam As New FileStream(pPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)

            Dim LogFileStreamReader As New StreamReader(LogFileSteam)

            ' List to store the lines
            Dim Lines As New List(Of String)()

            ' Read first line
            Dim Line As String = LogFileStreamReader.ReadLine

            ' If we still have a valid line
            While Line IsNot Nothing

                ' Add the line to the array
                Lines.Add(Line)

                ' Read the next line
                Line = LogFileStreamReader.ReadLine

            End While

            ' Close access to log file
            LogFileStreamReader.Close()
            LogFileSteam.Close()

            ' Setup list/array
            Dim Items As New List(Of ListViewItem)

            For i As Integer = Lines.Count - 1 To 0 Step -1

                Line = (Lines(i))

                ' Check for the string "Port pair", this is the primary flag
                If Line.Contains("Port pair") Then

                    ' Check for the string " | "
                    If Line.Contains(" | ") Then

                        'Get Date / Time, read as item to the left of the slip
                        Dim DateTimeArray As String() = Line.Split(" | ")
                        Dim DateTime As String = DateTimeArray(0)

                        ' Get string to the right of the "Port pair", we have already checked that this string exists in the code above (primary flag)
                        Dim PortPairArray As String() = Line.Split("Port pair")
                        Dim PortPair As String = PortPairArray(1)

                        ' Check for the string "->"
                        If PortPair.Contains("->") Then

                            ' Get string to the right of "->"
                            Dim ForwardArray As String() = PortPair.Split("->")
                            Dim Forward As String = ForwardArray(1)

                            ' Check for the string ","
                            If Forward.Contains(","c) Then

                                ' Get string to the left of ",", this value is the port number as a string
                                Dim PortStringArray As String() = Forward.Split(",")
                                Dim PortString As String = PortStringArray(0)

                                ' Create new listviewitem
                                ' Add the line to the listviewitem tag, used for double click on listviewitem, displays full line
                                Dim NewItem As New ListViewItem(DateTime) With {
                                    .Tag = Line
                                }

                                ' Set port string so subitem
                                NewItem.SubItems.Add(PortString)

                                ' Validate the port string
                                Dim CheckTempPort As Integer = -1
                                Dim ValidPort As Boolean = False

                                If Integer.TryParse(PortString, CheckTempPort) Then

                                    'Conversion succeeded

                                    ' Minimum port value
                                    If CheckTempPort >= 0 Then

                                        'Highest port value
                                        If CheckTempPort <= 65535 Then

                                            'Port is valid
                                            TempPort = CheckTempPort
                                            ValidPort = True

                                        End If

                                    End If

                                End If

                                ' Set validport to subitem
                                NewItem.SubItems.Add(ValidPort)

                                ' Add to items
                                Items.Add(NewItem)

                                If ValidPort Then

                                    ' We have a valid port, exit the loop
                                    Exit For

                                End If

                            End If

                        End If

                    End If

                End If

            Next

            ' Add items to listview
            LV_VPNLogFile.Items.AddRange(Items.ToArray)

            ' Return the port number
            Return TempPort

        Catch ex As Exception

            ' Return invalid port number
            Return -1

        End Try

    End Function

    Private Sub TMR_Main_Tick(sender As Object, e As EventArgs) Handles TMR_Main.Tick

        Try

            ' Increment the counter
            TimerCount += 1

            ' 60 ticks is 1 min
            If TimerCount = 60 Then

                ' Process task
                Dim DoTask As Task = CheckConnection()

            End If

            ' At 61 we reset the counter
            If TimerCount >= 61 Then

                ' Reset the counter
                TimerCount = 0

            End If

            ' Update the progressbar
            PRG_Main.Value = TimerCount

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Extra WndProc funcationality
    Protected Overrides Sub WndProc(ByRef m As Message)

        Try

            ' Raise window event
            Dim State As FormWindowState = Me.WindowState
            MyBase.WndProc(m)
            If Me.WindowState <> State Then Me.OnFormWindowStateChanged(EventArgs.Empty)

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Makes sure the problem minimizes to/from the system tray
    Protected Overridable Sub OnFormWindowStateChanged(ByVal e As EventArgs)

        Try

            ' Check the window state
            If Me.WindowState = FormWindowState.Normal Then

                ' Show the main program window
                Me.ShowInTaskbar = True
                Me.Show()
                Me.BringToFront()

            Else

                ' Hide to the system tray
                Me.ShowInTaskbar = False
                Me.Hide()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Runs at program startup
    Private Sub Main_Load(sender As Object, e As EventArgs) Handles MyBase.Load

        Try

            ' Are we upgrading from an older version of Quantum?
            If My.Settings.UpgradeRequired Then

                ' Copy settings from previous version
                My.Settings.Upgrade()
                My.Settings.UpgradeRequired = False

                My.Settings.Save()

            End If

            MigratePlaintextPassword()
            WipeOldVersionPasswords()

        Catch ex As Exception

            MessageBox.Show(ex.Message)

        End Try

        Try

            ' Set tooltip for custom checkbox
            TBE_Startup.SetToolTip(TT_Main)
            TBE_LogFile.SetToolTip(TT_Main)

            ' Set the main form title with version number
            Me.Text = My.Application.Info.AssemblyName & " - v" & My.Application.Info.Version.Major & "." & My.Application.Info.Version.Minor & "." & My.Application.Info.Version.Build

            ' Set the main form size
            Me.Size = New Size(433, 540)

            ' Make sure the first tab is selected
            TAB_Main.SelectedIndex = 0

            ' Set the systemtray right click menu
            NI_Main.ContextMenuStrip = CMS_Main

            ' If this is the first time the problem has been run
            If My.Settings.FirstRun = True Then

                ' Show program disclaimer
                MessageBox.Show(LNK_AboutProtonVPN.Text, "Disclaimer!")

                ' Update settings so this message is not shown again
                My.Settings.FirstRun = False
                My.Settings.Save()

                ' Add the program to autorun
                AddStartupEntry()

                ' Popup on screen
                Me.WindowState = FormWindowState.Normal
                Me.Show()

            Else

                Me.Close()

            End If

            ' Are we locating the ProtonVPN log files automaticlly?
            If My.Settings.AutoFindLog = True Then

                TBE_LogFile.Checked = True

                SetAutoLogFileLocation()

            End If

            ' If log file still does not exist
            If Not File.Exists(My.Settings.FilePath) Then

                ' If Quantum is not trying to find the log file automaticlly
                If My.Settings.AutoFindLog = False Then

                    ' Prompt the user to locate the log file
                    SelectLogFileManually(True)

                End If

            End If

            ' Update the select button UI
            UpdateSelectButton()

            ' Update UI with saved host/user/pass
            TXT_Host.Text = My.Settings.Host
            TXT_Username.Text = My.Settings.Username
            TXT_Password.Text = SavedPassword()
            CHK_IgnoreCert.Checked = My.Settings.IgnoreCertErrors
            UpdatePostScriptButton()

            ' Check registry for autorun and update UI
            Dim KeyPath As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Run\"

            Using Key As RegistryKey = Registry.CurrentUser.OpenSubKey(KeyPath, False)

                If Key IsNot Nothing Then

                    Dim ValueObject As Object = Key.GetValue("Quantum")

                    If ValueObject IsNot Nothing Then

                        ' Program is set to autorun
                        TBE_Startup.Checked = True

                    End If

                End If

            End Using

            UpdateConnectionUI()

            LogOutput("Quantum Started!", True, False)

            ' Call task to check for a qBittorrent connection
            Dim DoTask As Task = CheckConnection()

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    Private Sub SetAutoLogFileLocation()

        Try

            Dim Candidates As List(Of String) = OrderByNewestPortPair(GetCandidateLogPaths(True))

            If Candidates.Count = 0 Then Return

            For Each C As String In Candidates

                If FileContainsPortPair(C) Then

                    My.Settings.FilePath = C
                    My.Settings.Save()
                    Return

                End If

            Next

            My.Settings.FilePath = Candidates(0)
            My.Settings.Save()

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    Private Function GetCandidateLogPaths(ByVal pIncludeAutoSearch As Boolean) As List(Of String)

        Dim Yielded As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim Result As New List(Of String)

        If Not String.IsNullOrEmpty(My.Settings.FilePath) AndAlso File.Exists(My.Settings.FilePath) Then

            If Yielded.Add(My.Settings.FilePath) Then Result.Add(My.Settings.FilePath)

            Dim ManualDir As String = Path.GetDirectoryName(My.Settings.FilePath)

            If Not String.IsNullOrEmpty(ManualDir) Then

                For Each Name As String In New String() {"service-logs.1.txt", "client-logs.1.txt"}

                    Dim Sibling As String = Path.Combine(ManualDir, Name)

                    If File.Exists(Sibling) AndAlso Yielded.Add(Sibling) Then Result.Add(Sibling)

                Next

            End If

        End If

        If Not pIncludeAutoSearch Then Return Result

        Dim InstallRoot As String = ""

        Try

            Using Key As RegistryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Proton VPN_is1", False)

                If Key IsNot Nothing Then

                    Dim InstallObj As Object = Key.GetValue("InstallLocation")
                    Dim VersionObj As Object = Key.GetValue("DisplayVersion")

                    If TypeOf InstallObj Is String Then

                        InstallRoot = CStr(InstallObj)

                        If TypeOf VersionObj Is String Then

                            Dim Primary As String = Path.Combine(InstallRoot, "v" & CStr(VersionObj), "ServiceData", "Logs", "service-logs.txt")

                            If File.Exists(Primary) AndAlso Yielded.Add(Primary) Then Result.Add(Primary)

                        End If

                    End If

                End If

            End Using

        Catch
        End Try

        If String.IsNullOrEmpty(InstallRoot) OrElse Not Directory.Exists(InstallRoot) Then

            InstallRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Proton", "VPN")

        End If

        If Directory.Exists(InstallRoot) Then

            Dim ServiceFiles As New List(Of FileInfo)

            For Each VDir As String In Directory.GetDirectories(InstallRoot, "v*")

                For Each Name As String In New String() {"service-logs.txt", "service-logs.1.txt"}

                    Dim P As String = Path.Combine(VDir, "ServiceData", "Logs", Name)

                    If File.Exists(P) Then ServiceFiles.Add(New FileInfo(P))

                Next

            Next

            ServiceFiles.Sort(Function(a, b) b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc))

            For Each FI As FileInfo In ServiceFiles

                If Yielded.Add(FI.FullName) Then Result.Add(FI.FullName)

            Next

        End If

        Dim ClientLogsDir As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Proton", "Proton VPN", "Logs")

        If Directory.Exists(ClientLogsDir) Then

            Dim ClientFiles As New List(Of FileInfo)

            For Each Name As String In New String() {"client-logs.txt", "client-logs.1.txt"}

                Dim P As String = Path.Combine(ClientLogsDir, Name)

                If File.Exists(P) Then ClientFiles.Add(New FileInfo(P))

            Next

            ClientFiles.Sort(Function(a, b) b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc))

            For Each FI As FileInfo In ClientFiles

                If Yielded.Add(FI.FullName) Then Result.Add(FI.FullName)

            Next

        End If

        Return Result

    End Function

    Private Function OrderByNewestPortPair(ByVal pCandidates As List(Of String)) As List(Of String)

        Dim Stamps As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)

        For Each C As String In pCandidates

            Stamps(C) = LatestPortPairTime(C)

        Next

        Dim Ordered As New List(Of String)(pCandidates)

        Ordered.Sort(Function(a, b)
                         Dim ByTime As Integer = Stamps(b).CompareTo(Stamps(a))
                         If ByTime <> 0 Then Return ByTime
                         Return pCandidates.IndexOf(a).CompareTo(pCandidates.IndexOf(b))
                     End Function)

        Return Ordered

    End Function

    Private Function LatestPortPairTime(ByVal pPath As String) As DateTime

        Dim Latest As DateTime = DateTime.MinValue

        Try

            Using Reader As New StreamReader(New FileStream(pPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))

                Dim Line As String = Reader.ReadLine()

                While Line IsNot Nothing

                    If Line.Contains("Port pair") AndAlso Line.Contains(" | ") AndAlso Line.Contains("->") AndAlso Line.Contains(",") Then

                        Dim Stamp As DateTime

                        If DateTime.TryParse(Line.Split(" | ")(0).Trim(), Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.AdjustToUniversal Or Globalization.DateTimeStyles.AssumeUniversal, Stamp) AndAlso Stamp > Latest Then

                            Latest = Stamp

                        End If

                    End If

                    Line = Reader.ReadLine()

                End While

            End Using

        Catch
        End Try

        Return Latest

    End Function

    Private Function FileContainsPortPair(ByVal pPath As String) As Boolean

        Try

            Using Reader As New StreamReader(New FileStream(pPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))

                Dim Line As String = Reader.ReadLine()

                While Line IsNot Nothing

                    If Line.Contains("Port pair") AndAlso Line.Contains(" | ") AndAlso Line.Contains("->") AndAlso Line.Contains(",") Then

                        Return True

                    End If

                    Line = Reader.ReadLine()

                End While

            End Using

        Catch
        End Try

        Return False

    End Function

    ' Sets the label for the LogFile button
    Private Sub UpdateSelectButton()

        Try

            If File.Exists(My.Settings.FilePath) Then

                If My.Settings.AutoFindLog = True Then

                    ' If log file found update the UI
                    BTN_LogFile.Text = "ProtonVPN Log Files Found!"

                    BTN_LogFile.Enabled = False

                    ' Update the tooltips
                    TT_Main.SetToolTip(TBE_LogFile, My.Settings.FilePath)
                    TT_Main.SetToolTip(BTN_LogFile, "")

                Else

                    ' If log file found update the UI
                    BTN_LogFile.Text = "ProtonVPN Log Files Found!   (...)"

                    BTN_LogFile.Enabled = True

                    ' Update the tooltips
                    TT_Main.SetToolTip(TBE_LogFile, "Enabling this setting is recommended")
                    TT_Main.SetToolTip(BTN_LogFile, My.Settings.FilePath)

                End If

            Else

                If My.Settings.AutoFindLog = True Then

                    ' If log file not found update the UI
                    BTN_LogFile.Text = "Unable to locate ProtonVPN Logs File"

                    BTN_LogFile.Enabled = False

                    ' Update the tooltips
                    TT_Main.SetToolTip(TBE_LogFile, My.Settings.FilePath)
                    TT_Main.SetToolTip(BTN_LogFile, "")

                Else

                    ' If log file not found update the UI
                    BTN_LogFile.Text = "Unable to locate ProtonVPN Log Files   (...)"

                    BTN_LogFile.Enabled = True

                    ' Update the tooltips
                    TT_Main.SetToolTip(TBE_LogFile, "Enabling this setting is recommended")
                    TT_Main.SetToolTip(BTN_LogFile, My.Settings.FilePath)

                End If

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicked Test/Save button
    Private Sub BTN_TestSaveUpdate_Click(sender As Object, e As EventArgs) Handles BTN_TestSaveUpdate.Click

        Try

            If BTN_TestSaveUpdate.Text = "Update Port Now" Then

                Dim DoTaskUpdate As Task = CheckConnection()

            Else

                ' Call task to test then save settings
                Dim DoTaskTestSave As Task = TestSaveSettings()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Pormpts the user to find the ProtonVPN log file
    Private Sub SelectLogFileManually(ByVal Optional pForced As Boolean = False)

        Try

            ' See if we can get any information from the registry so we can provide default dir and path example
            Dim LogicLocation As Boolean = False

            Dim LogicFileLocation As String = ""

            Dim InstallLocationKeyPath As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Proton VPN_is1"

            Using InstallLocationKey As RegistryKey = Registry.LocalMachine.OpenSubKey(InstallLocationKeyPath, False)

                If InstallLocationKey IsNot Nothing Then

                    ' Get the install location
                    Dim InstallLocationObject As Object = InstallLocationKey.GetValue("InstallLocation")

                    If InstallLocationObject IsNot Nothing AndAlso TypeOf InstallLocationObject Is String Then

                        Using VersionKey As RegistryKey = Registry.LocalMachine.OpenSubKey(InstallLocationKeyPath, False)

                            'Get the ProtonVPN version
                            Dim VersionObject As Object = InstallLocationKey.GetValue("DisplayVersion")

                            If VersionObject IsNot Nothing AndAlso TypeOf VersionObject Is String Then

                                ' Combine found information into file path
                                LogicFileLocation = InstallLocationObject & "v" & VersionObject & "\ServiceData\Logs\service-logs.txt"

                                ' We found some infromation we can use
                                LogicLocation = True

                            End If

                        End Using

                    End If

                End If

            End Using

            ' If no valid file log exists use the forced dialog text
            If pForced = False Then

                If Not File.Exists(My.Settings.FilePath) Then

                    pForced = True

                End If

            End If

            Dim Result As DialogResult

            If LogicLocation Then

                If pForced = False Then

                    ' Show a yes/no dialog with a logic path example
                    Result = MessageBox.Show("Do you want to select a diffrent ProtonVPN log file location? Here is an example location of where you can find it: " & vbCrLf & LogicFileLocation, "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question)

                Else

                    ' Show a forced dialog with a logic path example
                    Result = MessageBox.Show("Quantum is unable to locate the ProtonVPN log file, you must select a log file in the next screen, here is an example location of where you can find it: " & vbCrLf & LogicFileLocation, "Confirmation", MessageBoxButtons.OK, MessageBoxIcon.Question)

                End If

            Else

                If pForced = False Then

                    ' Show a yes/no dialog with a static path example 
                    Result = MessageBox.Show("Do you want to select a diffrent ProtonVPN log file location? Here is an example location of where you can find it: " & vbCrLf & "C:\Program Files\Proton\VPN\v3.3.0\ServiceData\Logs\service-logs.txt", "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question)

                Else

                    ' Show a focred dialog with a static path example 
                    Result = MessageBox.Show("Quantum is unable to locate the ProtonVPN log file, you must select a log file in the next screen, here is an example location of where you can find it: " & vbCrLf & "C:\Program Files\Proton\VPN\v3.3.0\ServiceData\Logs\service-logs.txt", "Confirmation", MessageBoxButtons.OK, MessageBoxIcon.Question)

                End If

            End If

            If Result = DialogResult.Yes Or Result = DialogResult.OK Then

                ' User wants to locate log file
                Dim LogFileOpenFileDialog As New OpenFileDialog()

                If LogicLocation Then

                    If File.Exists(LogicFileLocation) Then

                        ' Set the inital dir if we have logic
                        LogFileOpenFileDialog.InitialDirectory = Path.GetDirectoryName(LogicFileLocation)

                    End If

                End If

                ' Setup file select dialog settings
                LogFileOpenFileDialog.Title = "Select the ProtonVPN log file"
                LogFileOpenFileDialog.Filter = "service-logs.txt | service-logs.txt"
                LogFileOpenFileDialog.Multiselect = False

                ' Show file select prompt
                If LogFileOpenFileDialog.ShowDialog() = DialogResult.OK Then

                    ' User has selected valid log file
                    My.Settings.FilePath = LogFileOpenFileDialog.FileName
                    My.Settings.Save()

                Else

                    ' Show warning if no currect valid log file selecetd
                    If Not File.Exists(My.Settings.FilePath) Then

                        ' Popup on desktop
                        Me.Show()
                        Me.WindowState = FormWindowState.Normal
                        Me.BringToFront()

                        MessageBox.Show("Quantum cannot run properly without a valid log file!!!", "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning)

                    End If

                End If

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Quantum log filter
    Private Sub LogOutput(ByVal pString As String, ByVal pLog As Boolean, ByVal pError As Boolean)

        Try

            ' Do we want to log this information?
            If pLog = True Then

                Dim Ignore As Boolean = False

                If LV_QLog.Items.Count > 0 Then

                    If LV_QLog.Items.Item(LV_QLog.Items.Count - 1).SubItems.Item(1).Text = pString Then

                        ' Event is the same as the last log entry, update the existing entrys date/time
                        LV_QLog.Items.Item(LV_QLog.Items.Count - 1).SubItems.Item(0).Text = DateAndTime.Now.ToString
                        Ignore = True

                    End If

                End If

                If Not Ignore Then

                    ' New event
                    Dim HeaderItem As New ListViewItem(DateAndTime.Now.ToString)
                    HeaderItem.SubItems.Add(pString)
                    LV_QLog.Items.Add(HeaderItem)

                End If

                ' Ensures last row is visible
                LV_QLog.Items(LV_QLog.Items.Count - 1).EnsureVisible()

                ' Dont show more then 100 entries
                If LV_QLog.Items.Count > 100 Then

                    LV_QLog.Items.RemoveAt(0)

                End If

            End If

            ' Are we logging an error?
            If pError = True Then

                ' Update toolstrip
                TSSL_Main.Text = "Error, check logs for more information - " & DateTime.Now.ToShortTimeString

            Else

                ' Update toolstrip
                TSSL_Main.Text = pString & " - " & DateTime.Now.ToShortTimeString

            End If

        Catch ex As Exception

        End Try

    End Sub

    ' User closed window or application is shutting down
    Private Sub Main_Closing(sender As Object, e As System.Windows.Forms.FormClosingEventArgs) Handles Me.Closing

        Try

            ' If we are not logging off, or shutting down
            If e.CloseReason <> CloseReason.WindowsShutDown Then

                ' Cancel closing the applcation and minimize to tray
                e.Cancel = True
                Me.WindowState = FormWindowState.Minimized
                Me.Hide()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User double clicked the Quantum icon in the system tray
    Private Sub NI_Main_MouseDoubleClick(sender As Object, e As MouseEventArgs) Handles NI_Main.MouseDoubleClick

        Try

            ' If we are currently on screen
            If Me.WindowState = FormWindowState.Normal Then

                ' Hide to system tray
                Me.Close()

            Else

                ' Currently in the system tray, popup on desktop
                Me.Show()
                Me.WindowState = FormWindowState.Normal
                Me.BringToFront()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicks a log entry for the ProtonVPN log
    Private Sub LV_VPNLogFile_DoubleClick(sender As Object, e As EventArgs) Handles LV_VPNLogFile.DoubleClick

        Try

            If LV_VPNLogFile.SelectedItems.Count > 0 Then

                ' Display the full unparsed line
                MessageBox.Show(LV_VPNLogFile.SelectedItems(0).Tag.ToString, "ProtonVPN Log File Entry")

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicks a log entry for the Quantum log
    Private Sub LV_QLog_DoubleClick(sender As Object, e As EventArgs) Handles LV_QLog.DoubleClick

        Try

            If LV_QLog.SelectedItems.Count > 0 Then

                ' Display the log entry
                MessageBox.Show(LV_QLog.SelectedItems(0).SubItems.Item(1).Text, "Quantum Log Event - " & LV_QLog.SelectedItems(0).SubItems.Item(0).Text)

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Add Quantum to the autorun registry
    Private Sub AddStartupEntry()

        Try

            Dim KeyPath As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"

            Using Key As RegistryKey = Registry.CurrentUser.OpenSubKey(KeyPath, True)

                ' If key exists, add applcation to autorun
                Key?.SetValue(Application.ProductName, Application.ExecutablePath)

            End Using

        Catch ex As Exception

            LogOutput(ex.Message, True, False)

        End Try

    End Sub

    ' Removes Quantum from the autorun registry
    Private Sub DeleteStartupEntry()

        Try

            Dim KeyPath As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"

            Using Key As RegistryKey = Registry.CurrentUser.OpenSubKey(KeyPath, True)

                ' If key exists, remove applcation from autorun
                Key?.DeleteValue(Application.ProductName, False)

            End Using

        Catch ex As Exception

            LogOutput(ex.Message, True, False)

        End Try

    End Sub

    ' User selected to exit applcation
    Private Sub TSMI_Exit_Click(sender As Object, e As EventArgs) Handles TSMI_Exit.Click

        Try

            ' Shutdown Quantum
            Application.Exit()

        Catch ex As Exception

        End Try

    End Sub

    ' Runs when the form is visiable, adjusts columns for better fit
    Private Sub Main_VisibleChanged(sender As Object, e As EventArgs) Handles Me.VisibleChanged

        Try

            ' Have we already done this?
            If Not LogScalingSet Then

                ' Make sure the form is visible, need to be on screen to work correctly
                If Me.Visible Then

                    Dim HeaderItem As New ListViewItem(DateTime.Now.ToString)
                    HeaderItem.SubItems.Add(LV_QLog.Columns.Item(1).Text)

                    ' Add dummy item to listview
                    LV_QLog.Items.Add(HeaderItem)

                    ' Auto resize columns
                    LV_QLog.AutoResizeColumns(ColumnHeaderAutoResizeStyle.ColumnContent)

                    ' Remove dummy
                    LV_QLog.Items.RemoveAt(0)

                    ' Adjust for scrollbar
                    CH_QEvent.Width = (LV_QLog.ClientSize.Width - CH_QDateTime.Width - SystemInformation.VerticalScrollBarWidth) - 7

                    ' Completed, doesnt need to be done again
                    LogScalingSet = True

                End If

            End If

            If Me.Visible = True Then

                'Change the label to 'Hide'
                TSMI_ShowHide.Text = "Hide"

            Else

                'Change the label to 'Show'
                TSMI_ShowHide.Text = "Show"

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicks hide/show in the system tray
    Private Sub TSMI_ShowHide_Click(sender As Object, e As EventArgs) Handles TSMI_ShowHide.Click

        Try

            If Me.Visible = True Then

                ' Close the window
                Me.Close()

            Else

                ' Popup on desktop
                Me.Show()
                Me.WindowState = FormWindowState.Normal
                Me.BringToFront()

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicks 'Update Port Now' in the system tray
    Private Sub TSMI_UpdateNow_Click(sender As Object, e As EventArgs) Handles TSMI_UpdateNow.Click

        Try

            ' Call task to test connection, this allways checks for an updated port
            Dim DoTask As Task = CheckConnection()

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Opens the default webbrowser to the Quantum GitHub page
    Private Sub LNK_About_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles LNK_About.LinkClicked

        Try

            ' Define URL
            Dim GitURL As String = "https://github.com/casi-3/Quantum-Reloaded"

            ' Launch the webbrowser
            Process.Start(New ProcessStartInfo(GitURL) With {.UseShellExecute = True})

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' Opens the default webbrowser to the Proton homepage
    Private Sub LNK_AboutProtonVPN_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles LNK_AboutProtonVPN.LinkClicked

        Try

            ' Define URL
            Dim ProtonURL As String = "https://proton.me/"

            ' Launch the webbrowser
            Process.Start(New ProcessStartInfo(ProtonURL) With {.UseShellExecute = True})

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicked set manual or automatic log file location
    Private Sub TBE_LogFile_CheckedChanged(sender As Object, e As EventArgs) Handles TBE_LogFile.CheckedChanged

        Try

            If TBE_LogFile.Checked Then

                ' User enabled automaic log file location
                My.Settings.AutoFindLog = True

            Else

                ' Prompt the user is sure they want to remove autorun
                Dim Result As DialogResult = MessageBox.Show("Are you sure you want to disable automatic log file location?", "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question)

                If Result = DialogResult.Yes Then

                    ' User disabled automatic log file location
                    My.Settings.AutoFindLog = False

                Else

                    ' User selected not to disable auto location, add the checkmark back
                    TBE_LogFile.Checked = True

                    My.Settings.AutoFindLog = True

                End If

            End If

            ' Save settings
            My.Settings.Save()

            ' Update UI
            UpdateSelectButton()

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    ' User clicked log file selcect button
    Private Sub BTN_LogFile_Click(sender As Object, e As EventArgs) Handles BTN_LogFile.Click

        Try

            ' Show prompt
            SelectLogFileManually()

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try

    End Sub

    Private Sub TBE_Startup_CheckedChanged(sender As Object, e As EventArgs) Handles TBE_Startup.CheckedChanged

        Try

            ' User enable autorun
            If TBE_Startup.Checked Then

                ' Add to registry
                AddStartupEntry()

            Else

                ' Prompt the user is sure they want to remove autorun
                Dim Result As DialogResult = MessageBox.Show("Are you sure you want to delete the startup entry?", "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question)

                If Result = DialogResult.Yes Then

                    ' Delete from registry
                    DeleteStartupEntry()

                Else

                    ' User selected not to remove from registry, add the checkmark back
                    TBE_Startup.Checked = True

                End If

            End If

        Catch ex As Exception

            LogOutput(ex.Message, True, True)

        End Try


    End Sub

    Private Sub UpdateConnectionUI()

        Dim Update As Boolean = False

        Dim TempHost As String = TXT_Host.Text
        If TempHost = TXT_Host.Tag Then
            TempHost = ""
        End If

        Dim TempUser As String = TXT_Username.Text
        If TempUser = TXT_Username.Tag Then
            TempUser = ""
        End If

        Dim TempPass As String = TXT_Password.Text
        If TempPass = TXT_Password.Tag Then
            TempPass = ""
        End If

        If TempHost = My.Settings.Host Then

            If TempUser = My.Settings.Username Then

                If TempPass = SavedPassword() Then

                    Update = True

                End If

            End If

        End If

        If Update = True Then

            BTN_TestSaveUpdate.Text = "Update Port Now"

        Else

            BTN_TestSaveUpdate.Text = "Test/Save Settings"

        End If

    End Sub

    Private Sub TXT_Host_TextChanged(sender As Object, e As EventArgs) Handles TXT_Host.TextChanged

        UpdateConnectionUI()

    End Sub

    Private Sub TXT_Username_TextChanged(sender As Object, e As EventArgs) Handles TXT_Username.TextChanged

        UpdateConnectionUI()

    End Sub

    Private Sub TXT_Password_TextChanged(sender As Object, e As EventArgs)

        UpdateConnectionUI()

    End Sub

    Private Sub BTN_ForgetCredentials_Click(sender As Object, e As EventArgs) Handles BTN_ForgetCredentials.Click

        If MessageBox.Show("Remove the saved username and password or API key?", "Forget credentials", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return

        SaveCredentials("", "")
        WipeOldVersionPasswords()
        TXT_Username.Text = ""
        TXT_Password.Text = ""
        LogOutput("Saved credentials removed", True, False)

    End Sub

    Private Sub CHK_IgnoreCert_CheckedChanged(sender As Object, e As EventArgs) Handles CHK_IgnoreCert.CheckedChanged

        My.Settings.IgnoreCertErrors = CHK_IgnoreCert.Checked
        My.Settings.Save()

    End Sub

End Class
