Imports System.Configuration
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Xml

Module CredentialStore

    Private Const Prefix As String = "dpapi:"
    Private ReadOnly Entropy As Byte() = Encoding.UTF8.GetBytes("Quantum Reloaded")

    Public Function Protect(pPlain As String) As String

        If String.IsNullOrEmpty(pPlain) Then Return ""

        Dim Data = ProtectedData.Protect(Encoding.UTF8.GetBytes(pPlain), Entropy, DataProtectionScope.CurrentUser)
        Return Prefix & Convert.ToBase64String(Data)

    End Function

    Public Function Unprotect(pStored As String) As String

        If String.IsNullOrEmpty(pStored) Then Return ""
        If Not IsProtected(pStored) Then Return pStored

        Try
            Dim Data = ProtectedData.Unprotect(Convert.FromBase64String(pStored.Substring(Prefix.Length)), Entropy, DataProtectionScope.CurrentUser)
            Return Encoding.UTF8.GetString(Data)
        Catch ex As Exception
            Return ""
        End Try

    End Function

    Public Function IsProtected(pStored As String) As Boolean

        Return pStored IsNot Nothing AndAlso pStored.StartsWith(Prefix, StringComparison.Ordinal)

    End Function

    Public Function SavedPassword() As String

        Return Unprotect(My.Settings.Password)

    End Function

    Public Sub SaveCredentials(pUsername As String, pPassword As String)

        My.Settings.Username = pUsername
        My.Settings.Password = Protect(pPassword)
        My.Settings.Save()

    End Sub

    Public Sub MigratePlaintextPassword()

        If Not String.IsNullOrEmpty(My.Settings.Password) AndAlso Not IsProtected(My.Settings.Password) Then
            My.Settings.Password = Protect(My.Settings.Password)
            My.Settings.Save()
        End If

    End Sub

    Public Function WipeOldVersionPasswords() As Integer

        Dim Wiped As Integer = 0
        Dim Current = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal).FilePath
        Dim VersionDir = Path.GetDirectoryName(Current)
        Dim AppDir = Path.GetDirectoryName(VersionDir)

        If String.IsNullOrEmpty(AppDir) OrElse Not Directory.Exists(AppDir) Then Return 0

        For Each Folder In Directory.GetDirectories(AppDir)

            If String.Equals(Path.GetFullPath(Folder), Path.GetFullPath(VersionDir), StringComparison.OrdinalIgnoreCase) Then Continue For

            Dim ConfigFile = Path.Combine(Folder, "user.config")
            If Not File.Exists(ConfigFile) Then Continue For

            Try
                Dim Doc As New XmlDocument()
                Doc.Load(ConfigFile)
                Dim Node = Doc.SelectSingleNode("//setting[@name='Password']/value")
                If Node IsNot Nothing AndAlso Node.InnerText.Length > 0 Then
                    Node.InnerText = ""
                    Doc.Save(ConfigFile)
                    Wiped += 1
                End If
            Catch ex As Exception
            End Try

        Next

        Return Wiped

    End Function

End Module
