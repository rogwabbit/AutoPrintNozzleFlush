# AutoPrintNozzleFlush

This is both a CLI that will automatically run a print job with the settings the user creates as well as a GUI desktop app that opens a GUI when there are no arguements.
The GUI allows people to generate a settings file. This settings file keeps the printer name, and printer settings in it.
We need to capture the windows printer settings from the windows dialog.
We need to use: DocumentProperties -> "winspool.Drv" / DEVMODE  / GetHdevmode
Because the settings we need are held in the DEVMODE memory, there are print driver specific and we need those specifis settings!
They will set all of the settings they need on the GUI, we will have a button that opens the windows specific printer driver settings and capture those settings.
Then they can select a file to print, pdf would be nice, but we can absolutly print pictures easily.
I would like the option to create a picture that tests each color of the printer to clean the nozzels out as well.
They will browse for the file path to a file to print and select the file, it could be the picture we create.
They will save / export the printer settings to a file.
Then they can run the job with the commandline.
Example commandline: AutoPrintNozzleFlush.exe -settings="C:\SettingsFile.apnf" 
And then it will print the document they choose to the printer with the exact settings we need from the printer driver.

It would also be nice for it to have an option to schedule it for them by putting it into the windows task scheduler in the GUI as well.
It should check for errors and display nice friendly messages when the user doesn't use the app correctly.
It will also return an errorcode to the command line if the application was not able to print.



## Stack
.NET 10 
Important we must use: DocumentProperties -> "winspool.Drv" / DEVMODE  / GetHdevmode

