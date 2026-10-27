# FluentView for Windows 11

A WinUI 3 desktop YouTube client using native Fluent 2 components with the official embedded YouTube player. This repository is currently a personal test build. Google OAuth requires an application-specific desktop Client ID.

The GitHub Actions workflow builds a self-signed development MSIX and uploads it as an artifact. The MSIX is not a Microsoft Store release or a production-signed package.

## 0.2.0 - Google OAuth and adaptive video cards

- Enter the **Desktop app OAuth Client ID** and **Client Secret** under Settings. The client secret and Google refresh token are kept in Windows Credential Locker, not source control. The token exchange and refresh operations both send the client secret along with PKCE for the initial exchange.
- The video grid now calculates columns from the available width, updates thumbnail dimensions at a 16:9 ratio, and allocates fixed height for two title lines plus the channel line. Resizing the window will reflow the cards.
- Build: GitHub Actions / Build Windows 11 MSIX. Personal self-signed test package. On an upgrade from 0.1.0.0, uninstall the previous personal build if Windows rejects the changed test signing certificate.
