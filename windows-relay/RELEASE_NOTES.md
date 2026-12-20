**Illustrated guide / 그림 설명서 / 図解ガイド: https://shincad.github.io/musedive-android/**

### 한국어
Mac 없이 Windows PC로 MuseDive for Android를 설치하고 Muse와 페어링하는 설치 도우미입니다. `MuseDive-Windows-Setup.exe`를 내려받아 더블클릭하면 한국어로 한 단계씩 안내합니다(.NET 설치 필요 없음).
- 처음 실행하면 Windows가 "PC 보호" 경고를 띄웁니다. 서명 인증서가 없는 새 프로그램이라서이며, **추가 정보 → 실행**을 누르면 됩니다. 이 페이지에서 받은 파일만 실행하세요.
- 설치 도우미는 Google 공식 주소(adb)와 MuseDive 공식 GitHub 릴리스에서만 파일을 받고, MuseDive APK는 공개된 체크섬과 대조합니다. SDK 토큰은 묻지도 저장하지도 않습니다.
- MuseDive for Android는 notef-neighbor의 커뮤니티 프로젝트이며 Meta와 관계없습니다.

### English
A setup program that installs MuseDive for Android and pairs it with Muse using a Windows PC instead of a Mac. Download `MuseDive-Windows-Setup.exe` and double-click it; it guides you step by step (no .NET install needed).
- Windows shows a "protected your PC" warning the first time because the program has no paid signing certificate: click **More info → Run anyway**. Only run the file from this page.
- The setup downloads only from Google (adb) and MuseDive's official GitHub releases, and checks the MuseDive APK against its published checksum. It never asks for or stores the SDK token.
- MuseDive for Android is a community project by notef-neighbor, not affiliated with Meta.

### 日本語
Mac の代わりに Windows PC で MuseDive for Android をインストールし、Muse とペアリングするセットアップです。`MuseDive-Windows-Setup.exe` をダウンロードしてダブルクリックすると、日本語で一つずつ案内します（.NET のインストール不要）。
- 初回は Windows が「PC が保護されました」と警告します。署名証明書のない新しいプログラムのためです。**詳細情報 → 実行** を押してください。このページから取得したファイルだけを実行してください。
- セットアップは Google（adb）と MuseDive 公式 GitHub リリースからのみファイルを取得し、MuseDive の APK を公開チェックサムと照合します。SDK トークンを尋ねたり保存したりしません。
- MuseDive for Android は notef-neighbor さんのコミュニティプロジェクトで、Meta とは関係ありません。

### Verify / 확인 / 確認
SHA-256 (`MuseDive-Windows-Setup.exe`): `{{SHA256}}`

Built on GitHub Actions from this tag's source. Check the build provenance with:
`gh attestation verify MuseDive-Windows-Setup.exe -R shincad/musedive-android`
