Option Strict On

Imports System.Globalization
Imports System.IO
Imports System.Text.RegularExpressions
Imports Microsoft.VisualBasic.FileIO

Partial Public Class Form1
    Private NotInheritable Class GamPlan
        Public ReadOnly Steps As New List(Of String())
        Public Property OutputFile As String
        Public Property Confirmation As String
        Public Property DeviceKind As String
        Public Property DeviceInputs As String()
        Public Property DeviceAction As String
        Public Property Destination As String
        Public Sub Add(ParamArray args As String())
            Steps.Add(args)
        End Sub
    End Class

    Private operationBusy As Boolean

    Private Shared Function RequireValue(value As String, label As String) As String
        value = value.Trim()
        If value.Length = 0 OrElse value.Any(Function(ch) Char.IsControl(ch)) Then
            Throw New ArgumentException("Enter a valid " & label & ".")
        End If
        Return value
    End Function

    Private Shared Function RequireMatch(value As String, pattern As String, label As String) As String
        value = RequireValue(value, label)
        If Not Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant) Then Throw New ArgumentException("Enter a valid " & label & ".")
        Return value
    End Function

    Private Shared Function Email(value As String, label As String) As String
        Return RequireMatch(value, "^[A-Za-z0-9_+][A-Za-z0-9_.+'-]*@[A-Za-z0-9][A-Za-z0-9.-]*\.[A-Za-z0-9]+$", label & " email address")
    End Function

    Private Shared Function Identifier(value As String, label As String) As String
        Return RequireMatch(value, "^[A-Za-z0-9_][A-Za-z0-9_-]*$", label)
    End Function

    Private Shared Function OuPath(value As String) As String
        value = RequireValue(value, "organizational unit path")
        If Not value.StartsWith("/", StringComparison.Ordinal) Then Throw New ArgumentException("Choose an organizational unit path starting with /.")
        Return value
    End Function

    Private Shared Function QueryLiteral(value As String) As String
        Return "'" & value.Replace("\", "\\").Replace("'", "\'") & "'"
    End Function

    Private Shared Function ReadCsvColumn(reader As TextReader, column As String) As List(Of String)
        Using parser As New TextFieldParser(reader)
            parser.SetDelimiters(",")
            parser.HasFieldsEnclosedInQuotes = True
            Dim header = parser.ReadFields()
            If header Is Nothing Then Throw New InvalidDataException("CSV is missing the " & column & " header.")
            Dim matching = Enumerable.Range(0, header.Length).Where(Function(index) String.Equals(header(index).Trim().TrimStart(ChrW(&HFEFF)), column, StringComparison.OrdinalIgnoreCase)).ToArray()
            If matching.Length <> 1 Then Throw New InvalidDataException("CSV must contain exactly one " & column & " column.")
            Dim values As New List(Of String)
            While Not parser.EndOfData
                Dim row = parser.ReadFields()
                If row Is Nothing OrElse row.Length <> header.Length OrElse String.IsNullOrWhiteSpace(row(matching(0))) Then
                    Throw New InvalidDataException("CSV has a missing or malformed " & column & " value.")
                End If
                values.Add(row(matching(0)).Trim())
            End While
            Return values
        End Using
    End Function

    Private Shared Function CsvPath(value As String) As String
        Dim fullPath = Path.GetFullPath(RequireValue(value, "CSV path"))
        If Not String.Equals(Path.GetExtension(fullPath), ".csv", StringComparison.OrdinalIgnoreCase) OrElse Not File.Exists(fullPath) Then
            Throw New ArgumentException("Select an existing .csv file.")
        End If
        Return fullPath
    End Function

    Private Shared Function OutputPath(prefix As String) As String
        Dim desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        If Not Directory.Exists(desktop) Then Throw New IOException("The Windows Desktop folder is not available.")
        Return Path.Combine(desktop, prefix & "_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) &
                            "_" & Guid.NewGuid().ToString("N").Substring(0, 8) & ".csv")
    End Function

    Private Function BuildPlan() As GamPlan
        Dim plan As New GamPlan
        Dim tab = TabControl1.SelectedTab

        If tab Is TabPageDevices Then
            plan.DeviceAction = RequireValue(ComboBoxDevicesAction.Text, "device action")
            Select Case ComboBoxDevicesScope.Text
                Case "Single"
                    plan.DeviceKind = RequireValue(ComboBoxDevicesTargetType.Text, "device target type")
                    plan.DeviceInputs = {RequireValue(TextBoxDevicesTarget.Text, "device identifier")}
                Case "Multiple"
                    plan.DeviceKind = "Asset ID"
                    Using reader = File.OpenText(CsvPath(TextBoxDevicesTarget.Text))
                        plan.DeviceInputs = ReadCsvColumn(reader, "assetid").ToArray()
                    End Using
                    If plan.DeviceInputs.Length = 0 Then Throw New ArgumentException("The device CSV has no asset IDs.")
                    If plan.DeviceInputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() <> plan.DeviceInputs.Length Then
                        Throw New ArgumentException("The device CSV lists an asset ID more than once.")
                    End If
                Case Else
                    Throw New ArgumentException("Choose a device scope.")
            End Select
            If plan.DeviceAction = "Move" Then plan.Destination = OuPath(ComboBoxDevicesDestination.Text)
            ' Build the same operation for preview and execution, substituting a verified ID only after lookup.
            DeviceArguments(plan, "<verified-device-id>")
        ElseIf tab Is TabPageUsers Then
            BuildUsers(plan)
        ElseIf tab Is TabPageFiles Then
            BuildFiles(plan)
        ElseIf tab Is TabPageDataTransfer Then
            Dim source = Email(TextBoxDataTransferSourceUser.Text, "source user")
            Dim destination = Email(TextBoxDataTransferDestinationUser.Text, "destination user")
            If String.Equals(source, destination, StringComparison.OrdinalIgnoreCase) Then Throw New ArgumentException("The source and destination users must be different.")
            Dim args As New List(Of String) From {"user", source, "transfer", "drive", destination}
            Dim scope = ComboBoxDataTransferScope.Text
            Select Case scope
                Case "Folder"
                    args.AddRange({"select", Identifier(TextBoxDataTransferDocumentID.Text, "folder ID")})
                Case "All But Folder"
                    args.AddRange({"skipids", Identifier(TextBoxDataTransferDocumentID.Text, "folder ID")})
                Case "All"
                Case Else
                    Throw New ArgumentException("Choose a transfer scope.")
            End Select
            args.AddRange({"retainrole", SelectedValue(ComboBoxDataTransferSourceUserRetainRole, "source role")})
            If scope <> "Folder" Then
                args.AddRange({"nonowner_retainrole", SelectedValue(ComboBoxDataTransferSourceUserRetainRoleShared, "shared file source role"),
                               "nonowner_targetrole", SelectedValue(ComboBoxDataTransferDestinationUserGainRoleShared, "shared file destination role")})
            End If
            plan.Add(args.ToArray())
            plan.Confirmation = "Transfer Drive data (" & scope & ") from " & source & " to " & destination & "?"
        ElseIf tab Is TabPageCourses Then
            BuildCourses(plan)
        ElseIf tab Is TabPageUserReport Then
            BuildReport(plan)
        Else
            Throw New ArgumentException("Choose an action tab first.")
        End If
        Return plan
    End Function

    Private Shared Function SelectedValue(control As ComboBox, label As String) As String
        Dim value = TryCast(control.SelectedItem, String)
        If value Is Nothing Then Throw New ArgumentException("Choose a " & label & ".")
        Return value
    End Function

    Private Shared Function DeviceArguments(plan As GamPlan, id As String) As String()
        Select Case plan.DeviceAction
            Case "Get Info" : Return {"info", "cros", id}
            Case "Move" : Return {"update", "cros", id, "ou", plan.Destination}
            Case "Enable" : Return {"update", "cros", id, "action", "reenable"}
            Case "Disable" : Return {"update", "cros", id, "action", "disable"}
            Case "Clear Profiles" : Return {"cros", id, "issuecommand", "command", "wipe_users", "doit"}
            Case "Powerwash" : Return {"cros", id, "issuecommand", "command", "remote_powerwash", "times_to_check_status", "10", "doit"}
            Case "Deprovision" : Return {"update", "cros", id, "action", "deprovision_retiring_device", "acknowledge_device_touch_requirement"}
            Case Else : Throw New ArgumentException("Choose a supported device action.")
        End Select
    End Function

    Private Sub BuildUsers(plan As GamPlan)
        Dim action = ComboBoxUsersAction.Text
        Dim scope = ComboBoxUsersScope.Text
        If scope = "OU" Then
            Dim target = OuPath(ComboBoxUsersTarget.Text)
            Select Case action
                Case "Get Info"
                    plan.Add("print", "users", "query", "orgUnitPath=" & QueryLiteral(target), "fields",
                             "primaryEmail,first_name,last_name,archived,suspended,creationTime,lastLoginTime")
                Case "Move"
                    Dim destination = OuPath(ComboBoxUsersDestination.Text)
                    plan.Add("org", target, "update", "user", "org", destination)
                    plan.Confirmation = "Move users from " & target & " to " & destination & "?"
                Case Else
                    Throw New ArgumentException("Choose a supported OU action.")
            End Select
            Return
        End If

        Dim prefix As New List(Of String)
        Dim user As String
        Dim summary As String
        Select Case scope
            Case "User"
                user = Email(TextBoxUsersTarget.Text, "user")
                summary = user
            Case "Users"
                summary = CsvPath(TextBoxUsersTarget.Text)
                prefix.AddRange({"csv", summary, "gam"})
                user = "~email"
            Case Else
                Throw New ArgumentException("Choose a user scope.")
        End Select

        If scope = "User" Then
            Select Case action
                Case "Get Info"
                    plan.Add("info", "user", user)
                    plan.Add("print", "courses", "teacher", user, "fields", "coursestate,name,id")
                    plan.Add("print", "courses", "student", user, "fields", "coursestate,name,id")
                    plan.Add("print", "groups", "member", user, "fields", "description")
                    Return
                Case "Recent Devices"
                    plan.Add("print", "cros", "query", "recent_user:" & user, "serialnumber", "assetid")
                    Return
                Case "Show Files"
                    plan.Add("user", user, "print", "filetree", "fields", "id,trashed,explicitlytrashed,size,mimetype,owners,parents")
                    plan.OutputFile = OutputPath(user)
                    Return
            End Select
        End If

        Select Case action
            Case "Move" : prefix.AddRange({"update", "user", user, "org", OuPath(ComboBoxUsersDestination.Text)})
            Case "Enable" : prefix.AddRange({"update", "user", user, "suspended", "off"})
            Case "Suspend" : prefix.AddRange({"update", "user", user, "suspended", "on"})
            Case "Archive" : prefix.AddRange({"update", "user", user, "archived", "on"})
            Case "Unarchive" : prefix.AddRange({"update", "user", user, "archived", "off"})
            Case "Add to Group", "Remove from Group"
                prefix.AddRange({"user", user, If(action = "Add to Group", "add", "delete"), "group",
                                 Email(ComboBoxUsersGroupDestination.Text, "group")})
            Case Else : Throw New ArgumentException("Choose a supported user action.")
        End Select

        plan.Add(prefix.ToArray())
        plan.Confirmation = action & ": " & summary & "?"
    End Sub

    Private Sub BuildFiles(plan As GamPlan)
        Dim id = Identifier(TextBoxFilesDocumentID.Text, "document ID")
        Dim actor = Email(TextBoxFilesUserWithAccess.Text, "user with access")
        Dim action = ComboBoxFilesAction.Text
        Select Case action
            Case "Get Info"
                plan.Add("user", actor, "show", "fileinfo", id, "filepath")
                Return
            Case "Untrash"
                plan.Add("user", actor, "untrash", "drivefile", id)
            Case "Assign Owner", "Add Editor", "Add Reader"
                Dim role = If(action = "Assign Owner", "owner", If(action = "Add Editor", "editor", "reader"))
                plan.Add("user", actor, "add", "drivefileacl", id, "user", Email(TextBoxFilesTargetUser.Text, "target user"), "role", role)
            Case "Remove Access"
                plan.Add("user", actor, "delete", "drivefileacl", id, Email(TextBoxFilesTargetUser.Text, "target user"))
            Case Else
                Throw New ArgumentException("Choose a supported file action.")
        End Select
        plan.Confirmation = action & " for Drive file " & id & "?"
    End Sub

    Private Sub BuildCourses(plan As GamPlan)
        Dim action = ComboBoxCoursesAction.Text
        Dim scope = ComboBoxCoursesScope.Text
        Dim args As New List(Of String)
        Dim id As String
        Dim summary As String
        Select Case scope
            Case "Single"
                id = RequireMatch(TextBoxCoursesCourseID.Text, "^(?:[A-Za-z0-9_][A-Za-z0-9_-]*|[dp]:[A-Za-z0-9_][A-Za-z0-9_.-]*)$", "course ID")
                summary = id
            Case "Multiple"
                summary = CsvPath(TextBoxCoursesCourseID.Text)
                args.AddRange({"csv", summary, "gam"})
                id = "~courseID"
            Case Else
                Throw New ArgumentException("Choose a course scope.")
        End Select
        If scope = "Single" Then
            Select Case action
                Case "Get Info"
                    plan.Add("info", "course", id)
                    Return
                Case "Show Members"
                    plan.Add("config", "csv_output_header_filter", "courseId,courseName,profile.emailAddress", "print", "course-participants", "course", id, "show", "teachers")
                    plan.Add("config", "csv_output_header_filter", "courseId,courseName,profile.emailAddress", "print", "course-participants", "course", id, "show", "students")
                    Return
                Case "Add Students", "Remove Students"
                    Dim path = CsvPath(TextBoxCoursesUser.Text)
                    plan.Add("csv", path, "gam", "course", id, If(action = "Add Students", "add", "remove"), "student", "~email")
                    plan.Confirmation = action & " in " & id & " using " & path & "?"
                    Return
            End Select
        End If

        Select Case action
            Case "Archive" : args.AddRange({"update", "course", id, "state", "archived"})
            Case "Unarchive" : args.AddRange({"update", "course", id, "state", "active"})
            Case "Assign Owner" : args.AddRange({"update", "course", id, "owner", Email(TextBoxCoursesUser.Text, "new owner")})
            Case "Add Teacher", "Add Student", "Remove Teacher", "Remove Student"
                Dim parts = action.ToLowerInvariant().Split(" "c)
                args.AddRange({"course", id, parts(0), parts(1), Email(TextBoxCoursesUser.Text, "participant")})
            Case Else : Throw New ArgumentException("Choose a supported course action.")
        End Select
        plan.Add(args.ToArray())
        plan.Confirmation = action & " for course scope " & summary & "?"
    End Sub

    Private Shared Function WholeNumber(value As String, label As String) As Long
        Dim result As Integer
        If Not Integer.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, result) Then Throw New ArgumentException("Enter a whole number for " & label & ".")
        Return CLng(result)
    End Function

    Private Shared Function BeforeOrAfter(control As ComboBox) As String
        Return If(SelectedValue(control, "date comparison") = ">", "<", ">")
    End Function

    Private Sub BuildReport(plan As GamPlan)
        Dim args As New List(Of String) From {"report", "users"}
        Dim fields As New List(Of String)
        If CheckBoxUserReportAttributesName.Checked Then fields.AddRange({"accounts:first_name", "accounts:last_name"})
        If CheckBoxUserReportAttributesSuspended.Checked Then fields.Add("accounts:is_suspended")
        If CheckBoxUserReportAttributesArchived.Checked Then fields.Add("accounts:is_archived")
        If CheckBoxUserReportAttributesLastLogin.Checked Then fields.Add("accounts:last_login_time")
        If CheckBoxUserReportAttributesCreated.Checked Then fields.Add("accounts:creation_time")
        If CheckBoxUserReportAttributesStorage.Checked Then fields.Add("accounts:drive_used_quota_in_mb")
        If fields.Count > 0 Then args.AddRange({"parameters", String.Join(",", fields)})
        If CheckBoxUserReportAttributesStorage.Checked Then args.Add("convertmbtogb")

        Dim filters As New List(Of String)
        Dim times As New List(Of String)
        If CheckBoxUserReportFiltersSuspended.Checked Then filters.Add("accounts:is_suspended==" & SelectedValue(ComboBoxUserReportFiltersSuspended, "suspended filter"))
        If CheckBoxUserReportFiltersArchived.Checked Then filters.Add("accounts:is_archived==" & SelectedValue(ComboBoxUserReportFiltersArchived, "archived filter"))
        If CheckBoxUserReportFiltersStorage.Checked Then
            Dim op = SelectedValue(ComboBoxUserReportFiltersStorage, "storage comparison")
            Dim mb = WholeNumber(TextBoxUserReportFiltersStorage.Text, "storage") * 1000L
            filters.Add("accounts:drive_used_quota_in_mb" & If(op = "=", "==", op) & mb.ToString(CultureInfo.InvariantCulture))
        End If
        If CheckBoxUserReportFiltersLastLogin.Checked Then
            filters.Add("accounts:last_login_time" & BeforeOrAfter(ComboBoxUserReportFiltersLastLogin) & "#filtertimelogin#")
            times.AddRange({"filtertimelogin", "-" & WholeNumber(TextBoxUserReportFiltersLastLogin.Text, "last login").ToString(CultureInfo.InvariantCulture) & "y"})
        ElseIf CheckBoxUserReportFiltersNeverLoggedIn.Checked Then
            filters.Add("accounts:last_login_time==#filtertimenever#")
            times.AddRange({"filtertimenever", "never"})
        End If
        If CheckBoxUserReportFiltersCreated.Checked Then
            filters.Add("accounts:creation_time" & BeforeOrAfter(ComboBoxUserReportFiltersCreated) & "#filtertimecreated#")
            times.AddRange({"filtertimecreated", "-" & WholeNumber(TextBoxUserReportFiltersCreated.Text, "account age").ToString(CultureInfo.InvariantCulture) & "y"})
        End If
        If filters.Count > 0 Then args.AddRange({"filters", String.Join(",", filters)})
        args.AddRange(times)
        plan.Add(args.ToArray())
        plan.OutputFile = OutputPath("GAM_User_Report")
    End Sub

    Private Shared Function Render(args As IEnumerable(Of String)) As String
        ' Display an argument preview; never pass this string to a shell.
        Return "& 'gam.exe' " & String.Join(" ", args.Select(Function(arg) "'" & arg.Replace("'", "''") & "'"))
    End Function

    Private Shared Function Preview(plan As GamPlan) As String
        If plan.DeviceInputs IsNot Nothing Then
            Return "Exact lookup by " & plan.DeviceKind & " for " & plan.DeviceInputs.Length.ToString(CultureInfo.InvariantCulture) &
                " device(s). No action runs unless every target is verified." & Environment.NewLine &
                Render(DeviceArguments(plan, "<verified-device-id>"))
        End If
        Dim previewText = "# PowerShell preview" & Environment.NewLine & String.Join(Environment.NewLine, plan.Steps.Select(Function(args) Render(args)))
        If plan.OutputFile IsNot Nothing Then previewText &= Environment.NewLine & "Output: new CSV on the Desktop after GAM succeeds."
        Return previewText
    End Function

    Private Sub ButtonShowCommand_Click(sender As Object, e As EventArgs) Handles ButtonShowCommand.Click
        If operationBusy Then Return
        Try
            RichTextBox1.Text = Preview(BuildPlan())
        Catch ex As Exception
            RichTextBox1.Text = ex.Message
        End Try
    End Sub

    Private Function ConfirmOperation(message As String) As Boolean
        Return MessageBox.Show(Me, message, "Confirm GAM action", MessageBoxButtons.OKCancel,
                               MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.OK
    End Function

    Private Sub SetBusy(value As Boolean)
        operationBusy = value
        If value Then
            SnapshotAndDisable(Me)
        Else
            RestoreStates()
        End If
    End Sub

    Private Sub KeepFormOpen(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        If operationBusy AndAlso e.CloseReason = CloseReason.UserClosing Then e.Cancel = True
    End Sub

    Private Shared Function DeviceSummary(device As ChromeDeviceTarget) As String
        Return "Serial: " & device.SerialNumber & " | Asset: " & device.AssetId & " | Device ID: " & device.DeviceId
    End Function

    Private Async Function ExecuteDevicePlanAsync(plan As GamPlan) As Task
        Dim targets As New List(Of ChromeDeviceTarget)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each targetInput As String In plan.DeviceInputs
            RichTextBox1.Text = "Checking exact device matches (" & (targets.Count + 1).ToString(CultureInfo.InvariantCulture) &
                " of " & plan.DeviceInputs.Length.ToString(CultureInfo.InvariantCulture) & ")..."
            Dim device = Await ChromeTargeting.ResolveAsync(plan.DeviceKind, targetInput)
            If Not seen.Add(device.DeviceId) Then Throw New InvalidOperationException("Two targets resolved to the same device. No action was run.")
            targets.Add(device)
        Next

        If plan.DeviceAction <> "Get Info" Then
            Dim summary = String.Join(Environment.NewLine, targets.Take(8).Select(Function(device) DeviceSummary(device)))
            RichTextBox1.Text = String.Join(Environment.NewLine, targets.Select(Function(device) DeviceSummary(device)))
            If targets.Count > 8 Then summary &= Environment.NewLine & "Full verified list is in the output pane."
            If plan.Destination IsNot Nothing Then summary &= Environment.NewLine & "Destination: " & plan.Destination
            If plan.DeviceAction = "Powerwash" OrElse plan.DeviceAction = "Clear Profiles" OrElse plan.DeviceAction = "Deprovision" Then
                summary &= Environment.NewLine & Environment.NewLine & "This may erase local data or require physical access to recover."
            End If
            If Not ConfirmOperation(plan.DeviceAction & " for " & targets.Count.ToString(CultureInfo.InvariantCulture) &
                                    " verified device(s)?" & Environment.NewLine & Environment.NewLine & summary) Then
                RichTextBox1.AppendText(Environment.NewLine & "Canceled. No device action was run.")
                Return
            End If
        End If

        Dim completed As Integer = 0
        For Each device In targets
            Try
                Dim output = Await RunForDisplayAsync(DeviceArguments(plan, device.DeviceId))
                If completed = 0 Then RichTextBox1.Clear()
                RichTextBox1.AppendText(DeviceSummary(device) & Environment.NewLine & output & Environment.NewLine)
                completed += 1
            Catch ex As Exception
                Throw New InvalidOperationException("Stopped after " & completed.ToString(CultureInfo.InvariantCulture) &
                    " of " & targets.Count.ToString(CultureInfo.InvariantCulture) & " completed. Check the status of this device before retrying: " &
                    DeviceSummary(device) & Environment.NewLine & ex.Message, ex)
            End Try
        Next
    End Function

    Private Shared Async Function RunForDisplayAsync(args As String(), Optional outputPath As String = Nothing) As Task(Of String)
        Dim warnings As String = Nothing
        Dim result = Await GamRunner.RunAsync(args, outputPath, diagnostics:=Sub(message) warnings = message)
        If outputPath IsNot Nothing Then result = "Saved: " & outputPath
        If Not String.IsNullOrWhiteSpace(warnings) Then
            result = result.TrimEnd() & Environment.NewLine & warnings.TrimEnd()
        ElseIf String.IsNullOrWhiteSpace(result) Then
            result = "GAM completed without output."
        End If
        Return result
    End Function

    Private Async Sub ButtonRun_Click(sender As Object, e As EventArgs) Handles ButtonRun.Click
        If operationBusy Then Return
        Try
            Dim plan = BuildPlan()
            If plan.Confirmation IsNot Nothing AndAlso Not ConfirmOperation(plan.Confirmation) Then
                RichTextBox1.Text = "Canceled. No changes were made."
                Return
            End If

            SetBusy(True)
            RichTextBox1.Text = "Running GAM..."
            If plan.DeviceInputs IsNot Nothing Then
                Await ExecuteDevicePlanAsync(plan)
            Else
                RichTextBox1.Clear()
                For Each args In plan.Steps
                    Dim result = Await RunForDisplayAsync(args, plan.OutputFile)
                    RichTextBox1.AppendText(result & Environment.NewLine)
                Next
            End If
        Catch ex As Exception
            RichTextBox1.AppendText(Environment.NewLine & "GAM action failed: " & ex.Message)
        Finally
            If operationBusy Then SetBusy(False)
        End Try
    End Sub

    Private Shared Async Function ReadDirectoryColumnAsync(args As String(), column As String) As Task(Of List(Of String))
        Dim csv = Await GamRunner.RunAsync(args)
        Using reader As New StringReader(csv)
            Return ReadCsvColumn(reader, column)
        End Using
    End Function

    Private Async Function RefreshDirectoryAsync() As Task
        If operationBusy Then Return
        SetBusy(True)
        Try
            Dim ous = ReadDirectoryColumnAsync({"print", "orgs", "fields", "orgUnitPath"}, "orgUnitPath")
            Dim groups = ReadDirectoryColumnAsync({"print", "groups", "fields", "email"}, "email")
            Await Task.WhenAll(ous, groups)
            OrgUnitPaths = ous.Result
            groupList = groups.Result
            ComboBoxDevicesDestination.DataSource = OrgUnitPaths.ToArray()
            ComboBoxUsersDestination.DataSource = OrgUnitPaths.ToArray()
            ComboBoxUsersTarget.DataSource = OrgUnitPaths.ToArray()
            ComboBoxUsersGroupDestination.DataSource = groupList.ToArray()
        Catch ex As Exception
            RichTextBox1.Text = "Could not load Google Workspace OUs and groups: " & ex.Message
        Finally
            SetBusy(False)
        End Try
    End Function

    Private Async Sub ButtonReload_Click(sender As Object, e As EventArgs) Handles ButtonReload.Click
        Await RefreshDirectoryAsync()
    End Sub

    Private Async Sub ButtonFind_Click(sender As Object, e As EventArgs) Handles ButtonFind.Click
        If operationBusy Then Return
        Try
            Dim search = RequireValue(TextBoxFind.Text, "search term")
            Dim args As String()
            Select Case ComboBoxFind.Text
                Case "OU", "Group"
                    Dim entries = If(ComboBoxFind.Text = "OU", OrgUnitPaths, groupList)
                    Dim matches = entries.Where(Function(entry) entry.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToArray()
                    RichTextBox1.Text = If(matches.Length = 0, "No matches found for: " & search, String.Join(Environment.NewLine, matches))
                    Return
                Case "User"
                    ' Directory expects a search expression. Restrict the term, not just its Windows quoting.
                    search = RequireMatch(search, "^[\p{L}\p{M}\p{Nd} .@_+\-']+$", "user search term")
                    Dim query = If(search.Contains("@"), "email:", "name:") & search
                    args = {"print", "users", "query", query, "fields", "primaryEmail,fullname"}
                Case "File"
                    Dim actor = Microsoft.VisualBasic.Interaction.InputBox("Enter the email of a user who has access to the file:", "User Required")
                    If String.IsNullOrWhiteSpace(actor) Then Return
                    args = {"user", Email(actor, "user with access"), "show", "filelist", "query", "fullText contains " & QueryLiteral(search), "title", "id"}
                Case Else
                    Throw New ArgumentException("Choose a search type.")
            End Select
            SetBusy(True)
            RichTextBox1.Text = Await RunForDisplayAsync(args)
        Catch ex As Exception
            RichTextBox1.Text = "Search failed: " & ex.Message
        Finally
            If operationBusy Then SetBusy(False)
        End Try
    End Sub
End Class
