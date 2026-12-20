# Privacy

ONE is a free app made by one private person. Short version: no account, no telemetry, no analytics. Everything ONE stores stays on your PC.

## Data stays on your PC

- `%APPDATA%\ONE`: settings, your sim profiles, play time and the log file
- `%LOCALAPPDATA%\ONE`: cached app logos and downloaded ONE updates

Uninstalling ONE removes the program; you can delete these folders yourself at any time.

## Connections the app makes

- **Update check**: about 20 seconds after it starts and then every 6 hours, ONE asks GitHub's API (api.github.com) whether there is a new version, and downloads it from GitHub when you choose to install it. You can turn the check off in Settings.
- **App logos**: ONE loads icons from the websites of the apps in its list, from the Steam store and, as a fallback, from Google's favicon service (google.com/s2/favicons). These sites receive your IP address and which logo is requested. Logos are cached on your PC.
- **Downloads page**: the buttons only open the publisher's website in your browser. ONE itself downloads nothing there.
- **Setup**: if the .NET 8 Desktop Runtime or Microsoft Edge WebView2 is missing, the setup downloads it from Microsoft.

For these requests the privacy policies of the respective providers apply. Legal basis: Art. 6(1)(b) and (f) GDPR (providing the features you use).

## Hardware detection

To recommend software for your wheel or pedals, ONE reads the list of connected USB devices on your PC. This list is only used locally and written to the local log; it is never sent anywhere.

## This repository

ONE and its setup are hosted on GitHub. When you visit this page or download a release, GitHub's [privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement) applies.

## Your rights

Under the GDPR you have the right to access, rectification, erasure, restriction of processing, data portability and to object to processing based on Art. 6(1)(f), and the right to lodge a complaint with a data protection supervisory authority. ONE's author stores no personal data about you. Questions: open an issue in this repository.
