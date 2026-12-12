Imports System.CodeDom
Imports System.ComponentModel
Imports System.IO
Imports System.Net.Mail
Imports System.Security
Imports System.Security.Cryptography
Imports System.Windows.Forms.VisualStyles.VisualStyleElement
Imports System.Windows.Forms.VisualStyles.VisualStyleElement.ToolBar
Imports Microsoft.VisualBasic.ApplicationServices

Partial Public Class Form1

    Private OrgUnitPaths As New List(Of String)
    Private groupList As New List(Of String)

    Private Async Sub Form1_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' Make sure the form sees key presses before controls
        Me.KeyPreview = True

        ' Default selections
        ComboBoxDevicesScope.SelectedItem = "Single"
        ComboBoxDevicesAction.SelectedItem = "Get Info"
        ComboBoxDevicesTargetType.SelectedItem = "Asset ID"
        ComboBoxUsersScope.SelectedItem = "User"
        ComboBoxUsersAction.SelectedItem = "Get Info"
        ComboBoxFilesAction.SelectedItem = "Get Info"
        ComboBoxDataTransferScope.SelectedItem = "All"
        ComboBoxDataTransferSourceUserRetainRole.SelectedItem = "None"
        ComboBoxDataTransferSourceUserRetainRoleShared.SelectedItem = "Current"
        ComboBoxDataTransferDestinationUserGainRoleShared.SelectedItem = "Source"
        ComboBoxCoursesScope.SelectedItem = "Single"
        ComboBoxCoursesAction.SelectedItem = "Get Info"
        ComboBoxFind.SelectedItem = "OU"
        ComboBoxUserReportFiltersSuspended.SelectedItem = "True"
        ComboBoxUserReportFiltersArchived.SelectedItem = "True"
        ComboBoxUserReportFiltersStorage.SelectedItem = "="
        ComboBoxUserReportFiltersLastLogin.SelectedItem = ">"
        ComboBoxUserReportFiltersCreated.SelectedItem = ">"

        ' Force all tabs to initialize
        For Each tab As TabPage In TabControl1.TabPages
            tab.Show()     ' Force layout
            tab.Hide()     ' Hide again
        Next
        TabControl1.SelectedIndex = 0 ' Go back to your default tab

        ' Load data asynchronously (don’t block UI)
        Await RefreshDirectoryAsync()
    End Sub


    Private Sub Form1_KeyDown(sender As Object, e As KeyEventArgs) Handles Me.KeyDown
        ' Make sure a control inside TabControl1 has focus
        If TabControl1.ContainsFocus Then
            ' Only trigger if the focused control is a TextBox
            Dim focusedCtrl As Control = Me.ActiveControl
            If TypeOf focusedCtrl Is System.Windows.Forms.TextBox Then
                If e.KeyCode = Keys.Enter Then
                    e.SuppressKeyPress = True
                    If e.Shift Then
                        ButtonRun.PerformClick()
                    Else
                        ButtonShowCommand.PerformClick()
                    End If
                End If
            End If
        End If
    End Sub


    ' Store original states here
    Private originalStates As New Dictionary(Of Control, Boolean)

    Private Sub SnapshotAndDisable(parent As Control)
        For Each ctrl As Control In parent.Controls
            ' Save original state
            If Not originalStates.ContainsKey(ctrl) Then
                originalStates(ctrl) = ctrl.Enabled
            End If

            ' Skip RichTextBox1 and ButtonCopy
            If ctrl IsNot RichTextBox1 AndAlso ctrl IsNot ButtonCopy Then
                ' Only disable if it's not a container
                If Not TypeOf ctrl Is TabPage AndAlso
               Not TypeOf ctrl Is Panel AndAlso
               Not TypeOf ctrl Is GroupBox AndAlso
               Not TypeOf ctrl Is TabControl Then
                    ctrl.Enabled = False
                End If
            End If

            ' Recurse into child containers
            If ctrl.HasChildren Then
                SnapshotAndDisable(ctrl)
            End If
        Next
    End Sub

    Private Sub RestoreStates()
        For Each kvp In originalStates
            kvp.Key.Enabled = kvp.Value
        Next
        originalStates.Clear()
    End Sub



    Private Sub ComboBoxDeviceScope_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxDevicesScope.SelectedIndexChanged
        Dim scope = ComboBoxDevicesScope.SelectedItem?.ToString()

        ' Always remove Get Info first
        If ComboBoxDevicesAction.Items.Contains("Get Info") AndAlso Not scope = "Single" Then
            ComboBoxDevicesAction.Items.Remove("Get Info")
        End If

        If scope = "Multiple" Then
            ' Action combo box
            If ComboBoxDevicesAction.SelectedItem Is Nothing OrElse ComboBoxDevicesAction.SelectedItem.ToString() = "Get Info" Then
                ComboBoxDevicesAction.SelectedItem = "Move"
            End If

            ' Target type combo box
            ComboBoxDevicesTargetType.Items.Add("CSV")
            ComboBoxDevicesTargetType.SelectedItem = "CSV"
            ComboBoxDevicesTargetType.Items.Remove("Asset ID")
            ComboBoxDevicesTargetType.Items.Remove("Serial Number")
            ComboBoxDevicesTargetType.Items.Remove("MAC Address")
            ComboBoxDevicesTargetType.Enabled = False

            ' Target text box
            If IO.File.Exists("C:\GAMWork\assetIDs.csv") Then
                TextBoxDevicesTarget.Text = "C:\GAMWork\assetIDs.csv"
            Else
                TextBoxDevicesTarget.Text = ""
            End If
            ButtonDevicesTargetSearch.Visible = True
            ButtonDevicesTargetEdit.Visible = True
            TextBoxDevicesTarget.Size = New Size(305, 23)

            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file must use ")
            ' Append bold text
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("assetid")
            RichTextBox1.Select(start, "assetid".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" for the header and only contain asset IDs (not serial numbers) ")

        ElseIf scope = "Single" Then
            ' Action combo box
            If Not ComboBoxDevicesAction.Items.Contains("Get Info") Then
                ComboBoxDevicesAction.Items.Insert(0, "Get Info")
                'ComboBoxDeviceAction.SelectedItem = "Get Info"
            End If

            ' Target type combo box
            ComboBoxDevicesTargetType.Enabled = True
            ComboBoxDevicesTargetType.Items.Remove("CSV")

            If Not ComboBoxDevicesTargetType.Items.Contains("Asset ID") Then
                ComboBoxDevicesTargetType.Items.Insert(0, "Asset ID")
            End If

            If Not ComboBoxDevicesTargetType.Items.Contains("Serial Number") Then
                ComboBoxDevicesTargetType.Items.Insert(1, "Serial Number")
            End If

            If Not ComboBoxDevicesTargetType.Items.Contains("MAC Address") Then
                ComboBoxDevicesTargetType.Items.Insert(2, "MAC Address")
            End If

            If ComboBoxDevicesTargetType.SelectedItem = "" Then
                ComboBoxDevicesTargetType.SelectedItem = "Asset ID"
            End If

            ' Target text box
            TextBoxDevicesTarget.Text = ""
            ButtonDevicesTargetSearch.Visible = False
            ButtonDevicesTargetEdit.Visible = False
            TextBoxDevicesTarget.Size = New Size(365, 23)
        End If
    End Sub

    Private Sub TextBoxDeviceTarget_KeyPress(sender As Object, e As KeyPressEventArgs) Handles TextBoxDevicesTarget.KeyPress
        ' Only restrict input if ComboBoxDeviceScope.SelectedItem is "Single"
        If ComboBoxDevicesScope.SelectedItem = "Single" Then
            ' Allow control keys (like Backspace, Delete, Enter, etc.)
            If Char.IsControl(e.KeyChar) Then
                Return
            End If

            ' Allow letters and digits only
            If Not Char.IsLetterOrDigit(e.KeyChar) Then
                e.Handled = True ' Block the key
            End If
        End If
    End Sub

    Private Sub ButtonDeviceSearch_Click(sender As Object, e As EventArgs) Handles ButtonDevicesTargetSearch.Click
        ' Create a new OpenFileDialog
        Dim openFileDialog As New OpenFileDialog()

        ' Set the dialog title
        openFileDialog.Title = "Select a CSV file"

        ' Set the initial directory to the user's desktop
        openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)

        ' Only allow CSV files
        openFileDialog.Filter = "CSV Files (*.csv)|*.csv"

        ' Prevent multiple selection
        openFileDialog.Multiselect = False

        ' Show the dialog and check if the user clicked OK
        If openFileDialog.ShowDialog() = DialogResult.OK Then
            ' Put the selected file path in the textbox
            TextBoxDevicesTarget.Text = openFileDialog.FileName
        End If
    End Sub

    Private Sub ButtonDeviceEdit_Click(sender As Object, e As EventArgs) Handles ButtonDevicesTargetEdit.Click
        Dim filePath As String = TextBoxDevicesTarget.Text

        If IO.File.Exists(filePath) AndAlso IO.Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase) Then
            Try
                Process.Start(New ProcessStartInfo(filePath) With {.UseShellExecute = True})
            Catch ex As Exception
                RichTextBox1.Text = "Error opening file: " & ex.Message
            End Try
        Else
            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file in the ")
            ' Append "Target" in bold
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Target")
            RichTextBox1.Select(start, "Target".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" text box does not exist")
        End If
    End Sub

    Private Sub ComboBoxDeviceAction_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxDevicesAction.SelectedIndexChanged
        If Not ComboBoxDevicesAction.SelectedItem = "Move" Then
            ComboBoxDevicesDestination.Enabled = False
        Else
            ComboBoxDevicesDestination.Enabled = True
        End If
    End Sub

    Private Sub ButtonOutputCopy_Click(sender As Object, e As EventArgs) Handles ButtonCopy.Click
        If Not String.IsNullOrEmpty(RichTextBox1.Text) Then
            Clipboard.SetText(RichTextBox1.Text)
        End If
    End Sub

    Private Sub ComboBoxUsersScope_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxUsersScope.SelectedIndexChanged
        Dim scope = ComboBoxUsersScope.SelectedItem?.ToString()

        ' Always remove Get Info
        If ComboBoxUsersAction.Items.Contains("Get Info") AndAlso Not scope = "User" Then
            ComboBoxUsersAction.Items.Remove("Get Info")
        End If

        ' Always remove Recent Devices
        If ComboBoxUsersAction.Items.Contains("Recent Devices") AndAlso Not scope = "User" Then
            ComboBoxUsersAction.Items.Remove("Recent Devices")
        End If

        ' Always remove Show Files
        If ComboBoxUsersAction.Items.Contains("Show Files") AndAlso Not scope = "User" Then
            ComboBoxUsersAction.Items.Remove("Show Files")
        End If

        ' Always remove Add to Group
        If ComboBoxUsersAction.Items.Contains("Add to Group") AndAlso Not scope = "User" AndAlso Not scope = "Users" Then
            ComboBoxUsersAction.Items.Remove("Add to Group")
        End If

        ' Always remove Remove from Group
        If ComboBoxUsersAction.Items.Contains("Remove from Group") AndAlso Not scope = "User" AndAlso Not scope = "Users" Then
            ComboBoxUsersAction.Items.Remove("Remove from Group")
        End If

        If scope = "User" Then
            ' Action combo box
            If Not ComboBoxUsersAction.Items.Contains("Get Info") Then
                ComboBoxUsersAction.Items.Insert(0, "Get Info")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Recent Devices") Then
                ComboBoxUsersAction.Items.Insert(1, "Recent Devices")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Show Files") Then
                ComboBoxUsersAction.Items.Insert(2, "Show Files")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Move") Then
                ComboBoxUsersAction.Items.Insert(3, "Move")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Enable") Then
                ComboBoxUsersAction.Items.Insert(4, "Enable")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Suspend") Then
                ComboBoxUsersAction.Items.Insert(5, "Suspend")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Archive") Then
                ComboBoxUsersAction.Items.Insert(6, "Archive")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Unarchive") Then
                ComboBoxUsersAction.Items.Insert(7, "Unarchive")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Add to Group") Then
                ComboBoxUsersAction.Items.Insert(8, "Add to Group")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Remove from Group") Then
                ComboBoxUsersAction.Items.Insert(9, "Remove from Group")
            End If

            If ComboBoxUsersAction.SelectedItem = "" Then
                ComboBoxUsersAction.SelectedItem = "Get Info"
            End If

            ' Target text box
            TextBoxUsersTarget.Visible = True
            TextBoxUsersTarget.Text = ""
            ButtonUsersTargetSearch.Visible = False
            ButtonUsersTargetEdit.Visible = False
            TextBoxUsersTarget.Size = New Size(487, 23)

            ' Target combo box
            ComboBoxUsersTarget.Visible = False

        ElseIf scope = "Users" Then
            ' Action combo box
            If ComboBoxUsersAction.Items.Contains("Get Info") Then
                ComboBoxUsersAction.Items.Remove("Get Info")
            End If
            If ComboBoxUsersAction.Items.Contains("Recent Devices") Then
                ComboBoxUsersAction.Items.Remove("Recent Devices")
            End If

            If Not ComboBoxUsersAction.Items.Contains("Move") Then
                ComboBoxUsersAction.Items.Insert(0, "Move")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Enable") Then
                ComboBoxUsersAction.Items.Insert(1, "Enable")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Suspend") Then
                ComboBoxUsersAction.Items.Insert(2, "Suspend")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Archive") Then
                ComboBoxUsersAction.Items.Insert(3, "Archive")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Unarchive") Then
                ComboBoxUsersAction.Items.Insert(4, "Unarchive")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Add to Group") Then
                ComboBoxUsersAction.Items.Insert(5, "Add to Group")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Remove from Group") Then
                ComboBoxUsersAction.Items.Insert(6, "Remove from Group")
            End If

            If ComboBoxUsersAction.SelectedItem = "" Then
                ComboBoxUsersAction.SelectedItem = "Move"
            End If

            ' Target text box
            TextBoxUsersTarget.Visible = True
            If IO.File.Exists("C:\GAMWork\users.csv") Then
                TextBoxUsersTarget.Text = "C:\GAMWork\users.csv"
            Else
                TextBoxUsersTarget.Text = ""
            End If
            ButtonUsersTargetSearch.Visible = True
            ButtonUsersTargetEdit.Visible = True
            TextBoxUsersTarget.Size = New Size(428, 23)

            ' Target combo box
            ComboBoxUsersTarget.Visible = False

            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file must use ")
            ' Append bold text
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("email")
            RichTextBox1.Select(start, "email".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" for the header and only contain email addresses")
        ElseIf scope = "OU" Then
            ' Action combo box
            If Not ComboBoxUsersAction.Items.Contains("Get Info") Then
                ComboBoxUsersAction.Items.Insert(0, "Get Info")
            End If
            If Not ComboBoxUsersAction.Items.Contains("Move") Then
                ComboBoxUsersAction.Items.Insert(1, "Move")
            End If
            If ComboBoxUsersAction.Items.Contains("Recent Devices") Then
                ComboBoxUsersAction.Items.Remove("Recent Devices")
            End If
            If ComboBoxUsersAction.Items.Contains("Enable") Then
                ComboBoxUsersAction.Items.Remove("Enable")
            End If
            If ComboBoxUsersAction.Items.Contains("Suspend") Then
                ComboBoxUsersAction.Items.Remove("Suspend")
            End If
            If ComboBoxUsersAction.Items.Contains("Archive") Then
                ComboBoxUsersAction.Items.Remove("Archive")
            End If
            If ComboBoxUsersAction.Items.Contains("Unarchive") Then
                ComboBoxUsersAction.Items.Remove("Unarchive")
            End If
            If ComboBoxUsersAction.Items.Contains("Add to Group") Then
                ComboBoxUsersAction.Items.Remove("Add to Group")
            End If
            If ComboBoxUsersAction.Items.Contains("Remove from Group") Then
                ComboBoxUsersAction.Items.Remove("Remove from Group")
            End If

            If ComboBoxUsersAction.SelectedItem = "" Then
                ComboBoxUsersAction.SelectedItem = "Get Info"
            End If

            ' Target combo box
            ComboBoxUsersTarget.Visible = True

            ' Target text box
            TextBoxUsersTarget.Visible = False
            ButtonUsersTargetSearch.Visible = False
            ButtonUsersTargetEdit.Visible = False
            TextBoxUsersTarget.Size = New Size(428, 23)
        End If
    End Sub

    Private Sub ComboBoxFilesAction_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxFilesAction.SelectedIndexChanged
        ' Default disabled
        TextBoxFilesTargetUser.Enabled = False

        ' Enable only if action is not "Get Info" AND not "Untrash"
        If ComboBoxFilesAction.SelectedItem.ToString() <> "Get Info" AndAlso ComboBoxFilesAction.SelectedItem.ToString() <> "Untrash" Then
            TextBoxFilesTargetUser.Enabled = True
        End If

        ' Change labels of text boxes if assigning an owner
        If ComboBoxFilesAction.SelectedItem = "Assign Owner" Then
            LabelFilesUserWithAccess.Text = "Current Owner"
            LabelFilesTargetUser.Text = "New Owner"
        Else
            LabelFilesUserWithAccess.Text = "User with Edit Access"
            LabelFilesTargetUser.Text = "Target User"
        End If
    End Sub


    Private Sub ComboBoxUsersAction_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxUsersAction.SelectedIndexChanged
        ' Destination box only needed for Move
        If ComboBoxUsersAction.SelectedItem = "Move" Then
            ComboBoxUsersDestination.Enabled = True
            ComboBoxUsersDestination.Visible = True
            ComboBoxUsersGroupDestination.Visible = False

            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("Users in the ")
            ' Append bold text
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Target")
            RichTextBox1.Select(start, "Target".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" OU will be moved to the ")
            ' Append bold text
            Dim start2 As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Destination")
            RichTextBox1.Select(start2, "Destination".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" OU")
        ElseIf ComboBoxUsersAction.SelectedItem = "Add to Group" OrElse ComboBoxUsersAction.SelectedItem = "Remove from Group" Then
            ComboBoxUsersDestination.Enabled = False
            ComboBoxUsersDestination.Visible = False
            ComboBoxUsersGroupDestination.Visible = True
        Else
            ComboBoxUsersDestination.Enabled = False
            ComboBoxUsersDestination.Visible = True
            ComboBoxUsersGroupDestination.Visible = False
        End If
    End Sub

    Private Sub TabControl1_SelectedIndexChanged(sender As Object, e As EventArgs) Handles TabControl1.SelectedIndexChanged
        If TabControl1.SelectedTab Is TabPageFiles OrElse TabControl1.SelectedTab Is TabPageDataTransfer Then
            ComboBoxFind.SelectedItem = "File"
        Else
            ComboBoxFind.SelectedItem = "OU"
        End If

    End Sub

    Private Sub TextBoxFind_KeyDown(sender As Object, e As KeyEventArgs) Handles TextBoxFind.KeyDown
        If e.KeyCode = Keys.Enter Then
            ButtonFind.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub TextBoxDevicesTarget_KeyDown(sender As Object, e As KeyEventArgs) Handles TextBoxDevicesTarget.KeyDown
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.Shift Then
            ' Shift + Enter
            ButtonRun.PerformClick()
            e.SuppressKeyPress = True
        ElseIf e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            ' Enter
            ButtonShowCommand.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub TextBoxUsersTarget_KeyDown(sender As Object, e As KeyEventArgs) Handles TextBoxUsersTarget.KeyDown
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.Shift Then
            ' Shift + Enter
            ButtonRun.PerformClick()
            e.SuppressKeyPress = True
        ElseIf e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            ' Enter
            ButtonShowCommand.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub ComboBoxDevicesDestination_KeyDown(sender As Object, e As KeyEventArgs) Handles ComboBoxDevicesDestination.KeyDown
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.Shift Then
            ' Shift + Enter
            ButtonRun.PerformClick()
            e.SuppressKeyPress = True
        ElseIf e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            ' Enter
            ButtonShowCommand.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub ComboBoxUsersTarget_KeyDown(sender As Object, e As KeyEventArgs) Handles ComboBoxUsersTarget.KeyDown
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.Shift Then
            ' Shift + Enter
            ButtonRun.PerformClick()
            e.SuppressKeyPress = True
        ElseIf e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            ' Enter
            ButtonShowCommand.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub ComboBoxUsersDestination_KeyDown(sender As Object, e As KeyEventArgs) Handles ComboBoxUsersDestination.KeyDown
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.Shift Then
            ' Shift + Enter
            ButtonRun.PerformClick()
            e.SuppressKeyPress = True
        ElseIf e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            ' Enter
            ButtonShowCommand.PerformClick()
            e.SuppressKeyPress = True
        End If
    End Sub

    Private Sub ComboBoxDataTransferScope_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxDataTransferScope.SelectedIndexChanged
        ' Default disabled
        TextBoxDataTransferDocumentID.Enabled = False
        ComboBoxDataTransferSourceUserRetainRoleShared.Enabled = False
        ComboBoxDataTransferDestinationUserGainRoleShared.Enabled = False

        ' Enable Document ID text box only if Scope is "Folder" or "All But Folder"
        If ComboBoxDataTransferScope.SelectedItem.ToString() = "Folder" OrElse
           ComboBoxDataTransferScope.SelectedItem.ToString() = "All But Folder" Then
            TextBoxDataTransferDocumentID.Enabled = True
        Else
            TextBoxDataTransferDocumentID.Enabled = False
        End If

        ' Enable Source User Retain Role Shared combo box only if Scope is "All" or "All But Folder"
        If ComboBoxDataTransferScope.SelectedItem.ToString() = "All" OrElse
           ComboBoxDataTransferScope.SelectedItem.ToString() = "All But Folder" Then
            ComboBoxDataTransferSourceUserRetainRoleShared.Enabled = True
        Else
            ComboBoxDataTransferSourceUserRetainRoleShared.Enabled = False
        End If

        ' Enable Destination User Gain Role (Shared) combo box only if Scope is "All" or "All But Folder"
        If ComboBoxDataTransferScope.SelectedItem.ToString() = "All" OrElse
           ComboBoxDataTransferScope.SelectedItem.ToString() = "All But Folder" Then
            ComboBoxDataTransferDestinationUserGainRoleShared.Enabled = True
        Else
            ComboBoxDataTransferDestinationUserGainRoleShared.Enabled = False
        End If
    End Sub

    Private Sub ComboBoxCoursesScope_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxCoursesScope.SelectedIndexChanged
        Dim scope = ComboBoxCoursesScope.SelectedItem?.ToString()

        ' Always remove Get Info
        If ComboBoxCoursesAction.Items.Contains("Get Info") AndAlso Not scope = "Single" Then
            ComboBoxCoursesAction.Items.Remove("Get Info")
        End If

        ' Always remove Show Members
        If ComboBoxCoursesAction.Items.Contains("Show Members") AndAlso Not scope = "Single" Then
            ComboBoxCoursesAction.Items.Remove("Show Members")
        End If

        ' Always remove Add Students
        If ComboBoxCoursesAction.Items.Contains("Add Students") AndAlso Not scope = "Single" Then
            ComboBoxCoursesAction.Items.Remove("Add Students")
        End If

        ' Always remove Remove Students
        If ComboBoxCoursesAction.Items.Contains("Remove Students") AndAlso Not scope = "Single" Then
            ComboBoxCoursesAction.Items.Remove("Remove Students")
        End If

        If scope = "Single" Then
            LabelCoursesCourseID.Text = "Course ID"

            ' Action combo box
            If Not ComboBoxCoursesAction.Items.Contains("Get Info") Then
                ComboBoxCoursesAction.Items.Insert(0, "Get Info")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Show Members") Then
                ComboBoxCoursesAction.Items.Insert(1, "Show Members")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Archive") Then
                ComboBoxCoursesAction.Items.Insert(2, "Archive")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Unarchive") Then
                ComboBoxCoursesAction.Items.Insert(3, "Unarchive")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Assign Owner") Then
                ComboBoxCoursesAction.Items.Insert(4, "Assign Owner")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Add Teacher") Then
                ComboBoxCoursesAction.Items.Insert(5, "Add Teacher")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Remove Teacher") Then
                ComboBoxCoursesAction.Items.Insert(6, "Remove Teacher")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Add Student") Then
                ComboBoxCoursesAction.Items.Insert(7, "Add Student")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Remove Student") Then
                ComboBoxCoursesAction.Items.Insert(8, "Remove Student")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Add Students") Then
                ComboBoxCoursesAction.Items.Insert(9, "Add Students")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Remove Students") Then
                ComboBoxCoursesAction.Items.Insert(10, "Remove Students")
            End If

            If ComboBoxCoursesAction.SelectedItem = "" Then
                ComboBoxCoursesAction.SelectedItem = "Get Info"
            End If

            If Not ComboBoxCoursesAction.SelectedItem = "Add Students" AndAlso Not ComboBoxCoursesAction.SelectedItem = "Remove Students" Then
                ' Clear output
                RichTextBox1.Clear()
            End If

            ' Courses CourseID text box
            TextBoxCoursesCourseID.Text = ""
            ButtonCoursesCourseIDSearch.Visible = False
            ButtonCoursesCourseIDEdit.Visible = False
            TextBoxCoursesCourseID.Size = New Size(250, 23)
        ElseIf scope = "Multiple" Then
            LabelCoursesCourseID.Text = "Course IDs"

            If ComboBoxCoursesAction.Items.Contains("Get Info") Then
                ComboBoxCoursesAction.Items.Remove("Get Info")
            End If
            If ComboBoxCoursesAction.Items.Contains("Add Students") Then
                ComboBoxCoursesAction.Items.Remove("Add Students")
            End If
            If ComboBoxCoursesAction.Items.Contains("Remove Students") Then
                ComboBoxCoursesAction.Items.Remove("Remove Students")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Archive") Then
                ComboBoxCoursesAction.Items.Insert(0, "Archive")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Unarchive") Then
                ComboBoxCoursesAction.Items.Insert(1, "Unarchive")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Assign Owner") Then
                ComboBoxCoursesAction.Items.Insert(2, "Assign Owner")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Add Teacher") Then
                ComboBoxCoursesAction.Items.Insert(3, "Add Teacher")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Add Student") Then
                ComboBoxCoursesAction.Items.Insert(4, "Add Student")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Remove Teacher") Then
                ComboBoxCoursesAction.Items.Insert(5, "Remove Teacher")
            End If
            If Not ComboBoxCoursesAction.Items.Contains("Remove Student") Then
                ComboBoxCoursesAction.Items.Insert(6, "Remove Student")
            End If

            If ComboBoxCoursesAction.SelectedItem = "" Then
                ComboBoxCoursesAction.SelectedItem = "Archive"
            End If

            ' Courses CourseID text box
            If IO.File.Exists("C:\GAMWork\courseIDs.csv") Then
                TextBoxCoursesCourseID.Text = "C:\GAMWork\courseIDs.csv"
            Else
                TextBoxUsersTarget.Text = ""
            End If
            ButtonCoursesCourseIDSearch.Visible = True
            ButtonCoursesCourseIDEdit.Visible = True
            TextBoxCoursesCourseID.Size = New Size(567, 23)

            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file must use ")
            ' Append bold text
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("courseID")
            RichTextBox1.Select(start, "courseID".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" for the header and only contain course IDs")
        End If
    End Sub

    ' Form-level variable to track previous selection
    Private previousCoursesAction As String = ""

    Private Sub ComboBoxCoursesAction_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxCoursesAction.SelectedIndexChanged
        Dim action = ComboBoxCoursesAction.SelectedItem?.ToString()

        ' Always disable TextBoxCoursesUser by default
        TextBoxCoursesUser.Enabled = False

        ' Actions that use a single user
        Dim singleUserActions As String() = {"Assign Owner", "Add Teacher", "Add Student", "Remove Teacher", "Remove Student"}

        ' --- Clear TextBox if coming from Add/Remove Students to something else ---
        If (previousCoursesAction = "Add Students" OrElse previousCoursesAction = "Remove Students") AndAlso (action <> "Add Students" AndAlso action <> "Remove Students") Then
            TextBoxCoursesUser.Text = ""
            RichTextBox1.Clear()
        End If

        ' --- Handle Single User Actions ---
        If singleUserActions.Contains(action) Then
            TextBoxCoursesUser.Size = New Size(179, 23)
            LabelCoursesUser.Text = "User"
            TextBoxCoursesUser.Enabled = True

            ' Hide buttons
            ButtonCoursesUsersEdit.Visible = False
            ButtonCoursesUsersSearch.Visible = False

            ' RichTextBox cleared already above if needed
            ' TextBox text preserved unless cleared above

            ' --- Handle Add/Remove Students ---
        ElseIf action = "Add Students" OrElse action = "Remove Students" Then
            TextBoxCoursesUser.Enabled = True
            TextBoxCoursesUser.Size = New Size(496, 23)
            LabelCoursesUser.Text = "Users"

            ' Always set CSV path if exists
            If IO.File.Exists("C:\GAMWork\users.csv") Then
                TextBoxCoursesUser.Text = "C:\GAMWork\users.csv"
            Else
                TextBoxCoursesUser.Text = ""
            End If

            ' Show buttons
            ButtonCoursesUsersEdit.Visible = True
            ButtonCoursesUsersSearch.Visible = True

            ' Update RichTextBox
            RichTextBox1.Clear()
            RichTextBox1.AppendText("The CSV file must use ")
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("email")
            RichTextBox1.Select(start, "email".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" for the header and only contain email addresses")

            ' --- Other Actions ---
        Else
            TextBoxCoursesUser.Enabled = False
            TextBoxCoursesUser.Size = New Size(179, 23)

            ' Hide buttons
            ButtonCoursesUsersEdit.Visible = False
            ButtonCoursesUsersSearch.Visible = False
        End If

        ' Update previous action
        previousCoursesAction = action
    End Sub




    Private Sub ButtonCoursesCourseIDSearch_Click(sender As Object, e As EventArgs) Handles ButtonCoursesCourseIDSearch.Click
        ' Create a new OpenFileDialog
        Dim openFileDialog As New OpenFileDialog()

        ' Set the dialog title
        openFileDialog.Title = "Select a CSV file"

        ' Set the initial directory to the user's desktop
        openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)

        ' Only allow CSV files
        openFileDialog.Filter = "CSV Files (*.csv)|*.csv"

        ' Prevent multiple selection
        openFileDialog.Multiselect = False

        ' Show the dialog and check if the user clicked OK
        If openFileDialog.ShowDialog() = DialogResult.OK Then
            ' Put the selected file path in the textbox
            TextBoxCoursesCourseID.Text = openFileDialog.FileName
        End If
    End Sub

    Private Sub ButtonCoursesCourseIDEdit_Click(sender As Object, e As EventArgs) Handles ButtonCoursesCourseIDEdit.Click
        Dim filePath As String = TextBoxCoursesCourseID.Text

        If IO.File.Exists(filePath) AndAlso IO.Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase) Then
            Try
                Process.Start(New ProcessStartInfo(filePath) With {.UseShellExecute = True})
            Catch ex As Exception
                RichTextBox1.Text = "Error opening file: " & ex.Message
            End Try
        Else
            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file in the ")
            ' Append "Target" in bold
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Course ID")
            RichTextBox1.Select(start, "Course ID".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" text box does not exist")
        End If
    End Sub

    Private Sub ButtonCoursesUsersEdit_Click(sender As Object, e As EventArgs) Handles ButtonCoursesUsersEdit.Click
        Dim filePath As String = TextBoxCoursesUser.Text

        If IO.File.Exists(filePath) AndAlso IO.Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase) Then
            Try
                Process.Start(New ProcessStartInfo(filePath) With {.UseShellExecute = True})
            Catch ex As Exception
                RichTextBox1.Text = "Error opening file: " & ex.Message
            End Try
        Else
            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file in the ")
            ' Append "Target" in bold
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Users")
            RichTextBox1.Select(start, "Users".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" text box does not exist")
        End If
    End Sub

    Private Sub ButtonCoursesUsersSearch_Click(sender As Object, e As EventArgs) Handles ButtonCoursesUsersSearch.Click
        ' Create a new OpenFileDialog
        Dim openFileDialog As New OpenFileDialog()

        ' Set the dialog title
        openFileDialog.Title = "Select a CSV file"

        ' Set the initial directory to the user's desktop
        openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)

        ' Only allow CSV files
        openFileDialog.Filter = "CSV Files (*.csv)|*.csv"

        ' Prevent multiple selection
        openFileDialog.Multiselect = False

        ' Show the dialog and check if the user clicked OK
        If openFileDialog.ShowDialog() = DialogResult.OK Then
            ' Put the selected file path in the textbox
            TextBoxCoursesUser.Text = openFileDialog.FileName
        End If
    End Sub

    Private Sub ButtonUsersTargetEdit_Click(sender As Object, e As EventArgs) Handles ButtonUsersTargetEdit.Click
        Dim filePath As String = TextBoxUsersTarget.Text

        If IO.File.Exists(filePath) AndAlso IO.Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase) Then
            Try
                Process.Start(New ProcessStartInfo(filePath) With {.UseShellExecute = True})
            Catch ex As Exception
                RichTextBox1.Text = "Error opening file: " & ex.Message
            End Try
        Else
            ' Clear previous text
            RichTextBox1.Clear()
            ' Append normal text
            RichTextBox1.AppendText("The CSV file in the ")
            ' Append "Target" in bold
            Dim start As Integer = RichTextBox1.TextLength
            RichTextBox1.AppendText("Target")
            RichTextBox1.Select(start, "Target".Length)
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Bold)
            ' Reset font to normal and append the rest
            RichTextBox1.SelectionStart = RichTextBox1.TextLength
            RichTextBox1.SelectionLength = 0
            RichTextBox1.SelectionFont = New Font(RichTextBox1.Font, FontStyle.Regular)
            RichTextBox1.AppendText(" text box does not exist")
        End If
    End Sub

    Private Sub ButtonUsersTargetSearch_Click(sender As Object, e As EventArgs) Handles ButtonUsersTargetSearch.Click
        ' Create a new OpenFileDialog
        Dim openFileDialog As New OpenFileDialog()

        ' Set the dialog title
        openFileDialog.Title = "Select a CSV file"

        ' Set the initial directory to the user's desktop
        openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)

        ' Only allow CSV files
        openFileDialog.Filter = "CSV Files (*.csv)|*.csv"

        ' Prevent multiple selection
        openFileDialog.Multiselect = False

        ' Show the dialog and check if the user clicked OK
        If openFileDialog.ShowDialog() = DialogResult.OK Then
            ' Put the selected file path in the textbox
            TextBoxUsersTarget.Text = openFileDialog.FileName
        End If
    End Sub

    Private Sub CheckBoxReportFiltersStorage_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersStorage.CheckedChanged
        If CheckBoxUserReportFiltersStorage.Checked Then
            CheckBoxUserReportAttributesStorage.Checked = True
            ComboBoxUserReportFiltersStorage.Enabled = True
            TextBoxUserReportFiltersStorage.Enabled = True
        Else
            ComboBoxUserReportFiltersStorage.Enabled = False
            TextBoxUserReportFiltersStorage.Enabled = False
        End If
    End Sub

    Private Sub CheckBoxReportAttributesStorage_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportAttributesStorage.CheckedChanged
        If CheckBoxUserReportAttributesStorage.Checked = False Then
            CheckBoxUserReportFiltersStorage.Checked = False
        End If
    End Sub

    Private Sub CheckBoxReportFiltersLastLogin_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersLastLogin.CheckedChanged
        If CheckBoxUserReportFiltersLastLogin.Checked Then
            CheckBoxUserReportAttributesLastLogin.Checked = True
            CheckBoxUserReportFiltersNeverLoggedIn.Checked = False
            ComboBoxUserReportFiltersLastLogin.Enabled = True
            TextBoxUserReportFiltersLastLogin.Enabled = True
        Else
            ComboBoxUserReportFiltersLastLogin.Enabled = False
            TextBoxUserReportFiltersLastLogin.Enabled = False
        End If
    End Sub

    Private Sub CheckBoxReportAttributesLastLoginDate_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportAttributesLastLogin.CheckedChanged
        If CheckBoxUserReportAttributesLastLogin.Checked = False Then
            CheckBoxUserReportFiltersLastLogin.Checked = False
            CheckBoxUserReportFiltersNeverLoggedIn.Checked = False
        End If
    End Sub

    Private Sub CheckBoxReportFiltersCreated_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersCreated.CheckedChanged
        If CheckBoxUserReportFiltersCreated.Checked Then
            CheckBoxUserReportAttributesCreated.Checked = True
            ComboBoxUserReportFiltersCreated.Enabled = True
            TextBoxUserReportFiltersCreated.Enabled = True
        Else
            ComboBoxUserReportFiltersCreated.Enabled = False
            TextBoxUserReportFiltersCreated.Enabled = False
        End If
    End Sub

    Private Sub CheckBoxReportAttributesCreationDate_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportAttributesCreated.CheckedChanged
        If CheckBoxUserReportAttributesCreated.Checked = False Then
            CheckBoxUserReportFiltersCreated.Checked = False
        End If
    End Sub

    Private Sub CheckBoxReportFiltersArchived_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersArchived.CheckedChanged
        If CheckBoxUserReportFiltersArchived.Checked Then
            CheckBoxUserReportAttributesArchived.Checked = True
            ComboBoxUserReportFiltersArchived.Enabled = True
        Else
            ComboBoxUserReportFiltersArchived.Enabled = False
        End If
    End Sub

    Private Sub CheckBoxReportAttributesArchived_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportAttributesArchived.CheckedChanged
        If CheckBoxUserReportAttributesArchived.Checked = False Then
            CheckBoxUserReportFiltersArchived.Checked = False
        End If
    End Sub

    Private Sub CheckBoxReportFiltersSuspended_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersSuspended.CheckedChanged
        If CheckBoxUserReportFiltersSuspended.Checked Then
            CheckBoxUserReportAttributesSuspended.Checked = True
            ComboBoxUserReportFiltersSuspended.Enabled = True
        Else
            ComboBoxUserReportFiltersSuspended.Enabled = False
        End If
    End Sub

    Private Sub CheckBoxReportAttributesSuspended_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportAttributesSuspended.CheckedChanged
        If CheckBoxUserReportAttributesSuspended.Checked = False Then
            CheckBoxUserReportFiltersSuspended.Checked = False
        End If
    End Sub
    Private Sub TextBoxUserReportFiltersStorage_KeyPress(sender As Object, e As KeyPressEventArgs) Handles TextBoxUserReportFiltersStorage.KeyPress
        ' Allow only digits and control characters (like Backspace)
        If Not Char.IsDigit(e.KeyChar) AndAlso Not Char.IsControl(e.KeyChar) Then
            e.Handled = True
        End If
    End Sub

    Private Sub TextBoxUserReportFiltersLastLogin_KeyPress(sender As Object, e As KeyPressEventArgs) Handles TextBoxUserReportFiltersLastLogin.KeyPress
        ' Allow only digits and control characters (like Backspace)
        If Not Char.IsDigit(e.KeyChar) AndAlso Not Char.IsControl(e.KeyChar) Then
            e.Handled = True
        End If
    End Sub

    Private Sub TextBoxUserReportFiltersCreated_KeyPress(sender As Object, e As KeyPressEventArgs) Handles TextBoxUserReportFiltersCreated.KeyPress
        ' Allow only digits and control characters (like Backspace)
        If Not Char.IsDigit(e.KeyChar) AndAlso Not Char.IsControl(e.KeyChar) Then
            e.Handled = True
        End If
    End Sub

    Private Sub CheckBoxUserReportFiltersNeverLoggedIn_CheckedChanged(sender As Object, e As EventArgs) Handles CheckBoxUserReportFiltersNeverLoggedIn.CheckedChanged
        If CheckBoxUserReportFiltersNeverLoggedIn.Checked = True Then
            CheckBoxUserReportFiltersLastLogin.Checked = False
            CheckBoxUserReportAttributesLastLogin.Checked = True
        End If
    End Sub

    Private Sub LinkLabelAboutGAMGitHub_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles LinkLabelAboutGAMGitHub.LinkClicked
        ' URL you want to open
        Dim url As String = "https://github.com/GAM-team/GAM"

        ' Open the default web browser
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show("Unable to open link: " & ex.Message)
        End Try
    End Sub

    Private Sub LinkLabelAboutGAMGUIGitHub_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles LinkLabelAboutGAMGUIGitHub.LinkClicked
        ' URL you want to open
        Dim url As String = "https://github.com/robert3288/gamgui"

        ' Open the default web browser
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show("Unable to open link: " & ex.Message)
        End Try
    End Sub
End Class
