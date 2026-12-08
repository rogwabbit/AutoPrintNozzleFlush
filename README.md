# AutoPrintNozzleFlush



This is a simple Windows application written in .NET 10 that allows you to automatically flush the nozzle of your 
Ink Jet printer at specified intervals. 
This can help prevent clogs and maintain print quality during long print jobs.

## Features
- Automatically flushes the nozzle of your Ink Jet printer by printing color patterns or pictures at user-defined intervals.
- (The more often you print the less likely the nozzle will clog for ink jet printers)
- Simple and easy-to-use interface.
- Supports any Ink Jet printer with windows drivers installed.
- Customizable flush intervals to suit your printing needs.
- Lightweight and efficient, running in the background without interfering with other tasks.
- Open-source and free to use.
- It can be used to print any picture or .PDF file on any schedule you want.
- It retains printer driver specific settings for wach printer like paper type, paper tray, quality, and any other settings you need.
- You can create settings for each seperate printer you own and save those settings.

## Installation
- Download the latest release from the [releases page](https://github.com/rogwabbit/AutoPrintNozzleFlush/releases)

![View Of Application](https://github.com/rogwabbit/AutoPrintNozzleFlush/blob/master/Resources/Screenshot.png)

### Usage
1. Run the application.
2. Select your Ink Jet printer from the list of available printers.
3. Click the "Printer Driver Settings" and change the paper tray / paper type and all the specific settings you want for your print job to execute.
4. You can select a .PDF or Image file to print or you can Generate an Image with a Flush pattern and all colors and use that "Create Nozzle Flush Picture" button.
5. Set the flush interval in minutes (e.g., Every Day or Once a Week).
6. You can also set the time of day for the flush to occur.
7. You must save the settings file to any directory you want.
8. You can Print Now to test it.
9. At the bottom you set the Windows Scheduler settings to run it on a schedule.

## Automating
You can RUN the application from the command line with the following parameters:
```console 
AutoPrintNozzleFlush.exe  -settings="C:\PATH_TO_Settings\NozzleFlush.apnf"
```

This will print the file specified in the settings file, with all of the printer specific settings you need for your printer.