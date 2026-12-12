Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports Microsoft.VisualBasic.FileIO

Friend NotInheritable Class ChromeDeviceTarget
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property SerialNumber As String
    Public ReadOnly Property AssetId As String
    Public ReadOnly Property WifiMac As String

    Friend Sub New(deviceId As String, serialNumber As String, assetId As String, wifiMac As String)
        Me.DeviceId = deviceId
        Me.SerialNumber = serialNumber
        Me.AssetId = assetId
        Me.WifiMac = wifiMac
    End Sub
End Class

Friend NotInheritable Class ChromeTargeting
    Private Sub New()
    End Sub

    ' Request the matching field as well as the stable ID. GAM's serial/asset
    ' queries can return partial matches, and wireless MACs can be duplicated.
    Public Shared Async Function ResolveAsync(kind As String, value As String) As Task(Of ChromeDeviceTarget)
        Dim normalized As String = ValidateTarget(kind, value)
        Dim queryOperator As String
        Select Case kind
            Case "Asset ID"
                queryOperator = "asset_id:"
            Case "Serial Number"
                queryOperator = "id:"
            Case "MAC Address"
                queryOperator = "wifi_mac:"
            Case Else
                Throw New ArgumentException("Choose a device identifier type.")
        End Select

        Dim csv As String = Await GamRunner.RunAsync(
            New String() {"print", "cros", "query", queryOperator & normalized,
                          "fields", "deviceId,serialNumber,annotatedAssetId,macAddress"})
        Return ParseExact(csv, kind, normalized)
    End Function

    Public Shared Function ParseExact(csv As String, kind As String, value As String) As ChromeDeviceTarget
        Dim normalized As String = ValidateTarget(kind, value)
        If String.IsNullOrWhiteSpace(csv) Then
            Throw New InvalidOperationException("GAM returned no device list. No action was taken.")
        End If

        Try
            Using parser As New TextFieldParser(New StringReader(csv.TrimStart(ChrW(&HFEFF))))
                parser.TextFieldType = FieldType.Delimited
                parser.SetDelimiters(",")
                parser.HasFieldsEnclosedInQuotes = True
                parser.TrimWhiteSpace = False

                Dim headers As String() = parser.ReadFields()
                If headers Is Nothing Then Throw New InvalidOperationException("GAM returned no device list. No action was taken.")
                Dim columns As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
                For i As Integer = 0 To headers.Length - 1
                    Dim name As String = headers(i).Trim()
                    If columns.ContainsKey(name) Then Throw New InvalidOperationException("GAM returned duplicate device columns. No action was taken.")
                    columns.Add(name, i)
                Next
                Dim idIndex As Integer
                If Not columns.TryGetValue("deviceId", idIndex) Then
                    Throw New InvalidOperationException("GAM's device list is missing the device ID column. No action was taken.")
                End If
                Dim serialIndex As Integer = ColumnIndex(columns, "serialNumber")
                Dim assetIndex As Integer = ColumnIndex(columns, "annotatedAssetId")
                Dim macIndex As Integer = ColumnIndex(columns, "macAddress")
                If (kind = "Serial Number" AndAlso serialIndex < 0) OrElse
                   (kind = "Asset ID" AndAlso assetIndex < 0) OrElse
                   (kind = "MAC Address" AndAlso macIndex < 0) Then
                    Throw New InvalidOperationException("GAM's device list is missing the matching field. No action was taken.")
                End If

                Dim exact As ChromeDeviceTarget = Nothing
                While Not parser.EndOfData
                    Dim row As String() = parser.ReadFields()
                    If row Is Nothing OrElse row.Length <> headers.Length Then
                        Throw New InvalidOperationException("GAM returned an invalid device row. No action was taken.")
                    End If
                    Dim actual As String
                    Select Case kind
                        Case "Asset ID"
                            actual = row(assetIndex)
                        Case "Serial Number"
                            actual = row(serialIndex)
                        Case Else
                            actual = NormalizeMac(row(macIndex))
                    End Select
                    If Not String.Equals(normalized, actual, StringComparison.OrdinalIgnoreCase) Then Continue While
                    If exact IsNot Nothing Then
                        Throw New InvalidOperationException("More than one device exactly matches that identifier. No action was taken.")
                    End If

                    Dim deviceId As String = row(idIndex)
                    ' Only pass a literal identifier, never a GAM selector, list, or option.
                    If Not Regex.IsMatch(deviceId, "\A[A-Za-z0-9][A-Za-z0-9-]{7,127}\z") Then
                        Throw New InvalidOperationException("The matched device has an invalid device ID. No action was taken.")
                    End If
                    exact = New ChromeDeviceTarget(deviceId, FieldValue(row, serialIndex),
                                                   FieldValue(row, assetIndex), FieldValue(row, macIndex))
                End While

                If exact Is Nothing Then Throw New InvalidOperationException("No device exactly matches that identifier. No action was taken.")
                Return exact
            End Using
        Catch ex As MalformedLineException
            Throw New InvalidOperationException("GAM returned an unreadable device list. No action was taken.", ex)
        End Try
    End Function

    Private Shared Function ColumnIndex(columns As Dictionary(Of String, Integer), field As String) As Integer
        Dim index As Integer
        Return If(columns.TryGetValue(field, index), index, -1)
    End Function

    Private Shared Function FieldValue(row As String(), index As Integer) As String
        Return If(index < 0, String.Empty, row(index))
    End Function

    Private Shared Function ValidateTarget(kind As String, value As String) As String
        Dim trimmed As String = If(value, String.Empty).Trim()
        Select Case kind
            Case "MAC Address"
                Dim normalized As String = NormalizeMac(trimmed)
                If normalized Is Nothing Then Throw New ArgumentException("Enter a complete 12-digit Wi-Fi MAC address.")
                Return normalized
            Case "Asset ID"
                If Not Regex.IsMatch(trimmed, "\A[A-Za-z0-9][A-Za-z0-9._, -]{0,127}\z") Then
                    Throw New ArgumentException("Enter one complete asset ID (letters, digits, spaces, commas, periods, underscores, or hyphens).")
                End If
                Return trimmed
            Case "Serial Number"
                If Not Regex.IsMatch(trimmed, "\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z") Then
                    Throw New ArgumentException("Enter one complete " & kind & " (letters, digits, periods, underscores, or hyphens).")
                End If
                Return trimmed
            Case Else
                Throw New ArgumentException("Choose a device identifier type.")
        End Select
    End Function

    Private Shared Function NormalizeMac(value As String) As String
        If String.IsNullOrEmpty(value) OrElse
           Not Regex.IsMatch(value, "\A(?:[0-9a-f]{12}|(?:[0-9a-f]{2}:){5}[0-9a-f]{2}|(?:[0-9a-f]{2}-){5}[0-9a-f]{2})\z", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant) Then
            Return Nothing
        End If
        Return value.Replace(":", "").Replace("-", "").ToLowerInvariant()
    End Function
End Class
