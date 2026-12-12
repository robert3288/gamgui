# gamgui
GAM GUI provides a graphical user interface for generating and running GAM commands. It includes commonly used commands for managing devices and users in Google Workspace, managing files in Google Drive, and creating user reports.

GAM for Windows must be installed, and the directory containing gam.exe must be included in the system or user's Path environment variable so it can be run from any location without specifying its full path.

Pressing Enter in any text box will show the command.
Pressing Shift + Enter in any text box will run the command.

<img width="960" height="741" alt="gamgui-users" src="https://github.com/user-attachments/assets/19a43161-88ed-481f-98c9-b342589606b0" />
<br><br>
<img width="960" height="741" alt="gamgui-datatransfer" src="https://github.com/user-attachments/assets/418d363e-f21f-4abe-9e69-cb56336cbc32" />
<br><br>
<img width="960" height="741" alt="gamgui-courses" src="https://github.com/user-attachments/assets/eaa5abc9-22e5-409b-acf1-b0d0f6fde662" />
<br><br>
<img width="960" height="741" alt="gamgui-userreport" src="https://github.com/user-attachments/assets/a6af0e7a-8f83-4325-8610-33a4c11be853" />

### Command safety and verification

- Run requires confirmation for changes. Device actions first resolve each input to one exact match and then use its verified Google device ID. If a lookup is missing or ambiguous, none of the devices in that batch are changed.
- Reports are saved to new CSV files on the Desktop only after GAM completes successfully. The app displays the saved path without opening the file automatically.
- Show Command displays an argument preview. Device previews use a placeholder because the exact target is looked up at runtime.
- The Windows build tests use a local fake GAM executable and sample data. They do not require Google Workspace credentials.
