# Releasing Nyanitor

Nyanitor checks `https://api.github.com/repos/4byc/Nyanitor/releases/latest` when it starts (`AppInfo.Repo`). Until that repo exists, is **public**, and has a release, the check quietly finds nothing.

## One-time setup (by hand)

1. On GitHub, create a **public** repository named `Nyanitor` under `4byc`.
2. In the project folder:

   ```powershell
   git init
   git add .
   git commit -m "Nyanitor 1.0.0"
   git branch -M main
   git remote add origin https://github.com/4byc/Nyanitor.git
   git push -u origin main
   ```

   `.gitignore` keeps `bin/`, `obj/`, `dist/`, the screenshots (they show this PC's hardware) and the internal design notes out.

## Every release

1. Raise `<Version>` in `src/PCHealth.App/PCHealth.App.csproj`. The first public release is 1.0.0; after that: fixes 1.0.0 → 1.0.1, new features 1.0.1 → 1.1.0. Never go down: Windows refuses to install an older MSI over a newer one, and the update check only offers higher numbers.
2. Build:

   ```powershell
   dotnet test tests\PCHealth.Tests
   dotnet publish src\PCHealth.App -c Release -o dist\app
   dotnet build installer -c Release
   ```

3. On GitHub: **Releases → Draft a new release**.
   - Tag: `v` + the version, e.g. `v1.0.1` (Nyanitor reads `tag_name`; it must look like `v1.2.3`).
   - Attach `dist\Nyanitor-Setup.msi` and `dist\Nyanitor-portable.zip`.
   - For Linux attach `Nyanitor-<version>-x86_64.AppImage` with exactly that kind of name: the Linux version reads its newest number from it, because the tag is the Windows version. Attach it to every release, also when only Windows changed.
   - Write the title and notes in English (Indonesian is only an in-app option).
   - Not a draft, not a pre-release (the API's "latest" skips both).
4. Done. Everyone running an older Nyanitor sees "Nyanitor 1.0.1 is available" with a **Download** button that opens the release page.

Never change the `UpgradeCode` in `installer/Package.wxs`: it is what lets a new MSI replace the old one.
