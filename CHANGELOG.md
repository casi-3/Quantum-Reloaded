# Changelog

## 1.6.3

### Security
- The qBittorrent password or API key is now encrypted with Windows DPAPI before it is saved, so only your Windows account on that PC can read it. A password saved in plain text by an older version is converted the first time 1.6.3 starts.
- The plain text copies kept in the settings folders of older versions are wiped when Quantum starts.

### Added
- A **Forget** button next to Test/Save/Update removes the saved username and password or API key, without touching the other settings.

## 1.6.2

### Added
- API key authentication for qBittorrent 5.2 and later. Paste the key (it starts with `qbt_`) in the password field; the username is then not needed. With a key, Quantum skips the login and sends the key in an `Authorization: Bearer` header.

### Fixed
- Quantum could send an old port to qBittorrent after ProtonVPN gave a new one, typically after a reboot or a ProtonVPN update. It used the first log file that contained a port, which could be an older file. It now reads every candidate log file and uses the most recent port line.

## 1.6.1

### Fixed
- "No valid port information found in logs" when a previous ProtonVPN version directory was left next to the current one. Quantum now scans every `v*\ServiceData\Logs\service-logs.txt` under the install root and picks the most recent.
- Same error when the log file Quantum was pointed at no longer received port updates. Quantum now also reads the per-user client log at `%LocalAppData%\Proton\Proton VPN\Logs\client-logs.txt`, which carries the same port information.

### Changed
- The active log file path shown in the settings is updated to the one Quantum actually found a port in, so the UI matches reality.

## 1.6.0 - Quantum Reloaded

Community continuation of Quantum 1.5.0 by UHAX (https://github.com/UHAXM1/Quantum).

### Added
- Option to ignore certificate errors, for a qBittorrent WebUI served over HTTPS with a self-signed certificate.
- Post-update script: run a `.bat`, `.cmd`, `.ps1` or `.exe` after the port is updated. The new port is passed as the first argument and as the `QUANTUM_PORT` environment variable. The exit code is logged.

### Changed
- The port is updated with a single targeted WebUI call instead of rewriting all preferences (safer with qBittorrent 5.2+).
- Updated to .NET 10.
- Distributed as a single self-contained `Quantum.exe`, no .NET runtime to install.

### Fixed
- The project builds again from a clean checkout (removed an unused reference that was missing from the project).

### Notes
- Tested against qBittorrent 5.2.
- qBittorrent 5.x validates the Host header including the port. Behind a reverse proxy or a port mapping this returns 401; see the Troubleshooting section in the README.
