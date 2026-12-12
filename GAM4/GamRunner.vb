Option Strict On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class GamRunner
    Private Shared ReadOnly CommandTimeout As TimeSpan = TimeSpan.FromMinutes(30)

    Private Sub New()
    End Sub

    ' ProcessStartInfo.ArgumentList is not available on .NET Framework. Quote each
    ' argument using the Windows C runtime rules (not cmd.exe escaping).
    Public Shared Function QuoteArgument(value As String) As String
        If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))
        If value.Any(Function(ch) Char.IsControl(ch)) Then
            Throw New ArgumentException("Command arguments cannot contain control characters.", NameOf(value))
        End If

        Dim quote As Char = ChrW(34)
        Dim slash As Char = ChrW(92)
        If value.Length > 0 AndAlso Not value.Any(Function(ch) Char.IsWhiteSpace(ch) OrElse ch = quote) Then
            Return value
        End If

        Dim result As New StringBuilder()
        result.Append(quote)
        Dim slashes As Integer = 0
        For Each ch As Char In value
            If ch = slash Then
                slashes += 1
            Else
                result.Append(slash, If(ch = quote, slashes * 2 + 1, slashes))
                result.Append(ch)
                slashes = 0
            End If
        Next
        result.Append(slash, slashes * 2)
        result.Append(quote)
        Return result.ToString()
    End Function

    Public Shared Async Function RunAsync(arguments As IEnumerable(Of String),
                                          Optional outputPath As String = Nothing,
                                          Optional executable As String = Nothing,
                                          Optional diagnostics As Action(Of String) = Nothing) As Task(Of String)
        If arguments Is Nothing Then Throw New ArgumentNullException(NameOf(arguments))
        Dim info As New ProcessStartInfo With {
            .FileName = ResolveExecutable(executable),
            .Arguments = String.Join(" ", arguments.Select(Function(arg) QuoteArgument(arg))),
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True
        }

        Dim destination As String = Nothing
        Dim pending As String = Nothing
        If outputPath IsNot Nothing Then
            destination = Path.GetFullPath(outputPath)
            If File.Exists(destination) OrElse Directory.Exists(destination) Then
                Throw New IOException("The report already exists: " & destination)
            End If
            pending = Path.Combine(Path.GetDirectoryName(destination), ".gam-export-" & Guid.NewGuid().ToString("N") & ".tmp")
        End If

        Dim report As FileStream = Nothing
        Dim ownsPendingFile As Boolean = False
        Try
            If pending IsNot Nothing Then
                report = New FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync:=True)
                ownsPendingFile = True
            End If

            Dim output As String = Nothing
            Dim diagnosticText As String
            Using child As New Process With {.StartInfo = info, .EnableRaisingEvents = True}
                Dim exited As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                AddHandler child.Exited, Sub(sender, e) exited.TrySetResult(True)
                If Not child.Start() Then Throw New IOException("Could not start GAM.")

                Dim stderr = child.StandardError.ReadToEndAsync()
                Dim stdout As Task(Of String) = Nothing
                Dim captureOutput As Task
                If report Is Nothing Then
                    stdout = child.StandardOutput.ReadToEndAsync()
                    captureOutput = stdout
                Else
                    captureOutput = child.StandardOutput.BaseStream.CopyToAsync(report)
                End If

                Dim completed = Task.WhenAll(New Task() {exited.Task, captureOutput, stderr})
                Using timer As New CancellationTokenSource()
                    Dim deadline = Task.Delay(CommandTimeout, timer.Token)
                    If Await Task.WhenAny(completed, deadline).ConfigureAwait(False) IsNot completed Then
                        Try
                            If Not child.HasExited Then child.Kill()
                        Catch ex As InvalidOperationException
                            ' The process exited between the status check and the kill.
                        Catch ex As System.ComponentModel.Win32Exception
                            Debug.WriteLine(ex.Message)
                        End Try
                        Dim observe = completed.ContinueWith(Sub(faulted) Debug.WriteLine(faulted.Exception),
                                                             TaskContinuationOptions.OnlyOnFaulted)
                        Throw New TimeoutException("GAM did not finish within 30 minutes. Verify any requested changes before retrying.")
                    End If
                    timer.Cancel()
                End Using

                Await completed.ConfigureAwait(False)
                diagnosticText = stderr.GetAwaiter().GetResult().Trim()
                output = If(stdout Is Nothing, String.Empty, stdout.GetAwaiter().GetResult())
                If child.ExitCode <> 0 Then
                    Dim detail = If(String.IsNullOrWhiteSpace(diagnosticText), output.Trim(), diagnosticText)
                    If detail.Length > 4000 Then detail = "…" & detail.Substring(detail.Length - 4000)
                    Throw New InvalidOperationException("GAM failed (exit code " & child.ExitCode & ")." &
                        If(detail.Length = 0, "", Environment.NewLine & detail))
                End If
            End Using

            If report IsNot Nothing Then
                report.Dispose()
                report = Nothing
                ' File.Move does not overwrite if another process created the report in the meantime.
                File.Move(pending, destination)
                ownsPendingFile = False
            End If

            If diagnostics IsNot Nothing AndAlso diagnosticText.Length > 0 Then diagnostics(diagnosticText)
            Return output
        Finally
            If report IsNot Nothing Then report.Dispose()
            If ownsPendingFile Then
                Try
                    File.Delete(pending)
                Catch ex As IOException
                    Debug.WriteLine(ex.Message)
                Catch ex As UnauthorizedAccessException
                    Debug.WriteLine(ex.Message)
                End Try
            End If
        End Try
    End Function

    Private Shared Function ResolveExecutable(explicitExecutable As String) As String
        If explicitExecutable IsNot Nothing Then
            If Not IsAbsoluteWindowsPath(explicitExecutable) Then
                Throw New ArgumentException("The GAM executable path must be absolute.")
            End If
            Dim fullName = Path.GetFullPath(explicitExecutable)
            If Not String.Equals(Path.GetExtension(fullName), ".exe", StringComparison.OrdinalIgnoreCase) OrElse
               Not File.Exists(fullName) Then
                Throw New FileNotFoundException("The specified GAM executable was not found.", fullName)
            End If
            Return fullName
        End If

        Dim currentDirectory = Path.GetFullPath(Environment.CurrentDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim configuredPaths = If(Environment.GetEnvironmentVariable("PATH"), "")
        For Each entry As String In configuredPaths.Split(Path.PathSeparator)
            Dim directory = entry.Trim().Trim(ChrW(34))
            If Not IsAbsoluteWindowsPath(directory) Then Continue For

            Try
                directory = Path.GetFullPath(directory)
                If String.Equals(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                 currentDirectory, StringComparison.OrdinalIgnoreCase) Then Continue For

                Dim candidate = Path.Combine(directory, "gam.exe")
                If File.Exists(candidate) Then Return candidate
            Catch ex As ArgumentException
                ' Ignore malformed PATH entries, rather than falling back to shell lookup.
            Catch ex As NotSupportedException
            Catch ex As PathTooLongException
            End Try
        Next

        Throw New FileNotFoundException("GAM was not found. Add the absolute directory containing gam.exe to PATH and restart GAM GUI.")
    End Function

    Private Shared Function IsAbsoluteWindowsPath(value As String) As Boolean
        If value.Length < 3 Then Return False
        Return (Char.IsLetter(value(0)) AndAlso value(1) = ":"c AndAlso
                (value(2) = Path.DirectorySeparatorChar OrElse value(2) = Path.AltDirectorySeparatorChar)) OrElse
               (value.StartsWith("\\", StringComparison.Ordinal) AndAlso
                Not value.StartsWith("\\?\", StringComparison.Ordinal) AndAlso
                Not value.StartsWith("\\.\", StringComparison.Ordinal))
    End Function
End Class
