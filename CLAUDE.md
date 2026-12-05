# Cloud Dublaj çalışma kuralları

- Her derlemeye gidecek gönderimde sürüm ve build numarası artırılır: `windows/Directory.Build.props`,
  `tv-webos/platform.js` (appBuild; Windows ile eşit olmalı), `.github/workflows/windows.yml` (artifact adları).
- Son commit'in ilk satırı (GitHub'da derlemenin adı olur): `vX.Y.Z · Build N · geliştirmenin kısa tanımı`.
