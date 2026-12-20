// Copyright 2026 shincad
// SPDX-License-Identifier: Apache-2.0

// Step-by-step setup for people who have never used adb: checks the PC's Bluetooth, fetches adb from Google,
// installs MuseDive from its official GitHub release (checksum verified), walks through the phone settings and
// runs the relay. It never asks for, reads or stores the SDK token. Messages are in Korean, English or Japanese.

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;
using static Text;

static class Setup
{
    const string MuseDivePackage = "gg.neighbor.musedive";
    const string MusePackage = "com.facebook.aura";
    const string LatestRelease = "https://api.github.com/repos/notef-neighbor/musedive-android/releases/latest";
    const string ReleaseDownloads = "https://github.com/notef-neighbor/musedive-android/releases/download/";
    const string ReleasesPage = "https://github.com/notef-neighbor/musedive-android/releases";
    const string PlatformTools = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip";
    const string PlatformToolsTerms = "https://developer.android.com/tools/releases/platform-tools";
    const string TokenPage = "https://gadgets.muse.ai/settings/sdk-tokens";
    const string GadgetName = "MuseGadget-win";
    const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    const string RunOnceValue = "MuseDiveSetup";
    const int Steps = 7;

    static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MuseDiveSetup");
    static readonly HttpClient Http = CreateHttp();
    static string adb = "";
    static string serial = "";
    static bool ownAdb;
    static int sdk;

    public static async Task<int> RunAsync()
    {
        Console.Title = L("MuseDive 설치 도우미", "MuseDive setup", "MuseDive セットアップ");
        using (var runOnce = Registry.CurrentUser.OpenSubKey(RunOnceKey, writable: true))
            runOnce?.DeleteValue(RunOnceValue, throwOnMissingValue: false);
        try
        {
            return await Run();
        }
        catch (Exception e)
        {
            Bad(L($"예상하지 못한 오류로 멈췄습니다: {e.Message}",
                  $"Stopped by an unexpected error: {e.Message}",
                  $"予期しないエラーで停止しました: {e.Message}"));
            return 1;
        }
        finally
        {
            if (ownAdb && adb.Length > 0) Exec(adb, "kill-server");
            if (!Console.IsInputRedirected)
            {
                Console.WriteLine();
                Console.Write(L("Enter를 누르면 창을 닫습니다.", "Press Enter to close.", "Enter キーで閉じます。"));
                Console.ReadLine();
            }
        }
    }

    static async Task<int> Run()
    {
        Banner();

        Step(1, L("PC 블루투스 확인", "Checking this PC's Bluetooth", "PC の Bluetooth を確認"));
        if (await CheckBluetooth() is int stop) return stop;

        Step(2, L("안드로이드 연결 도구(adb) 준비", "Preparing the Android connection tool (adb)", "Android 接続ツール（adb）の準備"));
        if (!await PrepareAdb()) return 1;

        Step(3, L("폰 연결", "Connecting the phone", "スマホの接続"));
        if (!await ConnectPhone()) return 1;

        Step(4, L("MuseDive 앱 설치", "Installing MuseDive", "MuseDive のインストール"));
        if (!await InstallMuseDive()) return 1;

        Step(5, L("Muse 앱 확인", "Checking the Muse app", "Muse アプリの確認"));
        await CheckMuse();

        Step(6, L("MuseDive 설정", "Setting up MuseDive", "MuseDive の設定"));
        if (await PrepareMuseDive())
        {
            Good(L("이미 페어링돼 있으므로 더 할 일이 없습니다.", "Already paired: nothing more to do.", "すでにペアリング済みです。これ以上の作業はありません。"));
            return 0;
        }

        Step(7, L("Muse와 페어링", "Pairing with Muse", "Muse とペアリング"));
        bool paired = await Pair();
        Finish(paired);
        return paired ? 0 : 1;
    }

    // ---------- 1. Bluetooth ----------

    static async Task<int?> CheckBluetooth()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter == null || !adapter.IsLowEnergySupported)
        {
            Bad(L("이 PC에서 블루투스를 찾지 못했습니다. 블루투스를 켜거나 USB 블루투스 동글을 꽂고 다시 실행하세요.",
                  "No Bluetooth found. Turn Bluetooth on or plug in a USB Bluetooth adapter, then run this again.",
                  "Bluetooth が見つかりません。Bluetooth をオンにするか USB Bluetooth アダプターを挿してから、もう一度実行してください。"));
            return 1;
        }
        if (!adapter.IsPeripheralRoleSupported)
        {
            Bad(L("이 PC의 블루투스 장치는 필요한 기능(BLE 주변기기 역할)을 지원하지 않습니다. 다른 PC나 블루투스 동글이 필요합니다.",
                  "This Bluetooth adapter cannot act as a BLE peripheral. Use another PC or Bluetooth adapter.",
                  "この PC の Bluetooth は必要な機能（BLE ペリフェラル）に対応していません。別の PC か Bluetooth アダプターが必要です。"));
            return 1;
        }
        var radio = await adapter.GetRadioAsync();
        if (radio.State != RadioState.On)
        {
            Info(L("블루투스를 켭니다.", "Turning Bluetooth on.", "Bluetooth をオンにします。"));
            await radio.SetStateAsync(RadioState.On);
            await Task.Delay(3000);
            if (radio.State != RadioState.On)
            {
                Bad(L("블루투스를 켜지 못했습니다. Windows 설정 > 블루투스 및 장치에서 켠 뒤 다시 실행하세요.",
                      "Could not turn Bluetooth on. Turn it on in Windows Settings, then run this again.",
                      "Bluetooth をオンにできませんでした。Windows の設定でオンにしてから、もう一度実行してください。"));
                return 1;
            }
        }

        var name = Program.RadioName() ?? "";
        if (name.StartsWith("MuseGadget", StringComparison.Ordinal))
        {
            Good(L($"블루투스 준비됨 (이름: {name})", $"Bluetooth ready (name: {name})", $"Bluetooth の準備完了（名前: {name}）"));
            return null;
        }

        Info(L($"이 PC의 블루투스 이름은 \"{name}\"입니다. Muse 앱은 이름이 MuseGadget으로 시작하는 기기만 찾습니다.",
               $"This PC's Bluetooth name is \"{name}\". The Muse app finds only devices named MuseGadget…",
               $"この PC の Bluetooth 名は「{name}」です。Muse アプリは名前が MuseGadget で始まる機器しか見つけません。"));
        Info(L($"컴퓨터 이름은 그대로 두고 블루투스 이름만 \"{GadgetName}\"(으)로 바꿉니다. 끝나면 되돌릴 수 있습니다.",
               $"Only the Bluetooth name changes to \"{GadgetName}\"; the computer name stays. You can restore it afterwards.",
               $"コンピューター名はそのままで、Bluetooth 名だけを「{GadgetName}」に変えます。終わったら元に戻せます。"));
        if (!Ask(L("블루투스 이름을 바꿀까요? 관리자 권한 확인 창이 뜹니다",
                   "Change the Bluetooth name? Windows asks for administrator rights",
                   "Bluetooth 名を変えますか？ 管理者の確認画面が表示されます"), true))
        {
            Bad(L("이름을 바꾸지 않으면 Muse가 이 PC를 찾지 못해서 여기서 멈춥니다.",
                  "Without the new name Muse cannot find this PC. Stopping.",
                  "名前を変えないと Muse がこの PC を見つけられないため、ここで終了します。"));
            return 1;
        }
        if (!RunElevated($"--set-bt-name {GadgetName}"))
        {
            Bad(L("이름을 바꾸지 못했습니다. 관리자 권한 확인 창에서 '예'를 눌러야 합니다.",
                  "The name was not changed. Choose Yes in the administrator prompt.",
                  "名前を変更できませんでした。管理者の確認画面で「はい」を選んでください。"));
            return 1;
        }

        Good(L("블루투스 이름을 바꿨습니다. 새 이름은 Windows를 다시 시작해야 적용됩니다.",
               "Bluetooth name changed. Windows applies it after a restart.",
               "Bluetooth 名を変更しました。新しい名前は Windows の再起動後に有効になります。"));
        using (var runOnce = Registry.CurrentUser.CreateSubKey(RunOnceKey))
            runOnce.SetValue(RunOnceValue, $"\"{Environment.ProcessPath}\"");
        Info(L("다시 시작하고 로그인하면 이 설치 도우미가 자동으로 다시 열려서 이어서 진행합니다.",
               "After the restart this setup opens again by itself and continues.",
               "再起動してサインインすると、このセットアップが自動で開いて続きから進みます。"));
        if (Ask(L("지금 다시 시작할까요? 열려 있는 작업을 먼저 저장하세요",
                  "Restart now? Save your work first",
                  "今すぐ再起動しますか？ 開いている作業は先に保存してください"), false))
        {
            Exec("shutdown", "/r /t 15");
            Info(L("15초 뒤에 다시 시작합니다.", "Restarting in 15 seconds.", "15 秒後に再起動します。"));
        }
        else
        {
            Info(L("준비되면 직접 다시 시작하세요.", "Restart Windows when you are ready.", "準備ができたら Windows を再起動してください。"));
        }
        return 0;
    }

    static bool RunElevated(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            process!.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;   // the user chose No
        }
    }

    // ---------- 2. adb ----------

    static async Task<bool> PrepareAdb()
    {
        var found = FindAdb();
        if (found != null)
        {
            adb = found;
            ownAdb = found.StartsWith(Home, StringComparison.OrdinalIgnoreCase);
            Good(L("adb 준비됨", "adb ready", "adb の準備完了"));
            return true;
        }

        Info(L("adb를 Google 공식 주소에서 내려받습니다(약 8MB). 폰과 PC를 연결하는 공식 도구입니다.",
               "Downloading adb from Google (about 8 MB). It is the official tool that connects the PC and the phone.",
               "adb を Google の公式サイトからダウンロードします（約 8 MB）。PC とスマホをつなぐ公式ツールです。"));
        Info(L($"이용약관: {PlatformToolsTerms}", $"Terms: {PlatformToolsTerms}", $"利用規約: {PlatformToolsTerms}"));
        if (!Ask(L("약관에 동의하고 내려받을까요?", "Accept the terms and download?", "規約に同意してダウンロードしますか？"), true)) return false;

        Directory.CreateDirectory(Home);
        var zip = Path.Combine(Home, "platform-tools.zip");
        try
        {
            await Download(PlatformTools, zip);
            ZipFile.ExtractToDirectory(zip, Home, overwriteFiles: true);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
        {
            Bad(L($"adb를 내려받지 못했습니다. 인터넷 연결을 확인하세요. ({e.Message})",
                  $"Could not download adb. Check the internet connection. ({e.Message})",
                  $"adb をダウンロードできませんでした。インターネット接続を確認してください。({e.Message})"));
            return false;
        }
        finally
        {
            File.Delete(zip);
        }
        adb = Path.Combine(Home, "platform-tools", "adb.exe");
        ownAdb = true;
        if (!File.Exists(adb))
        {
            Bad(L("내려받은 파일에 adb가 없습니다.", "adb is missing from the download.", "ダウンロードしたファイルに adb がありません。"));
            return false;
        }
        Good(L("adb 준비됨", "adb ready", "adb の準備完了"));
        return true;
    }

    static string? FindAdb()
    {
        var places = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var sdkRoot in new[] {
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk"),
            Home })
        {
            if (!string.IsNullOrEmpty(sdkRoot)) places.Add(Path.Combine(sdkRoot, "platform-tools"));
        }
        foreach (var place in places)
        {
            try
            {
                var candidate = Path.Combine(place.Trim('"'), "adb.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    // ---------- 3. Phone ----------

    static async Task<bool> ConnectPhone()
    {
        Exec(adb, "start-server");
        bool guided = false, askedToAllow = false;
        while (true)
        {
            var devices = Exec(adb, "devices").Split('\n').Skip(1)
                .Select(line => line.Trim().Split('\t'))
                .Where(parts => parts.Length == 2)
                .ToList();
            var ready = devices.Where(d => d[1] == "device").Select(d => d[0]).ToList();
            if (ready.Count == 1) { serial = ready[0]; break; }
            if (ready.Count > 1)
            {
                Info(L("폰이 여러 대 연결돼 있습니다. 페어링할 폰의 번호를 고르세요.",
                       "Several phones are connected. Choose the one to pair.",
                       "複数のスマホがつながっています。ペアリングするスマホの番号を選んでください。"));
                for (int i = 0; i < ready.Count; i++)
                    Console.WriteLine($"   {i + 1}. {AdbFor(ready[i], "shell getprop ro.product.model").Trim()} ({ready[i]})");
                Console.Write("   > ");
                if (int.TryParse(Console.ReadLine(), out var choice) && choice >= 1 && choice <= ready.Count)
                {
                    serial = ready[choice - 1];
                    break;
                }
                continue;
            }
            if (devices.Any(d => d[1] == "unauthorized") && !askedToAllow)
            {
                askedToAllow = true;
                Info(L("폰 화면에 'USB 디버깅을 허용하시겠습니까?' 창이 떠 있습니다. '이 컴퓨터에서 항상 허용'에 체크하고 '허용'을 누르세요.",
                       "The phone asks \"Allow USB debugging?\". Tick \"Always allow from this computer\" and tap Allow.",
                       "スマホに「USB デバッグを許可しますか？」と表示されています。「このパソコンからのデバッグを常に許可する」にチェックして「許可」をタップしてください。"));
            }
            else if (!guided)
            {
                guided = true;
                Info(L("폰을 PC에 연결해 주세요.", "Connect the phone to this PC:", "スマホを PC につないでください。"));
                Console.WriteLine(L(
                    "   1. 폰을 USB 케이블로 PC에 연결합니다. (충전 전용 케이블은 안 됩니다)\n" +
                    "   2. 개발자 옵션 켜기: 설정 > 휴대전화 정보 > 소프트웨어 정보 > '빌드번호'를 7번 누릅니다.\n" +
                    "      (기종마다 위치가 조금 다릅니다. 설정 검색창에 '빌드번호'를 쳐도 됩니다)\n" +
                    "   3. 설정 > 개발자 옵션 > 'USB 디버깅'을 켭니다.\n" +
                    "   4. 폰에 허용 창이 뜨면 '허용'을 누릅니다.",
                    "   1. Connect the phone by USB (charge-only cables do not work).\n" +
                    "   2. Turn on Developer options: Settings > About phone > tap Build number 7 times.\n" +
                    "   3. Settings > Developer options > turn on USB debugging.\n" +
                    "   4. Tap Allow when the phone asks.",
                    "   1. スマホを USB ケーブルで PC につなぎます。（充電専用ケーブルは使えません）\n" +
                    "   2. 開発者向けオプションをオンにします: 設定 > デバイス情報（端末情報）> 「ビルド番号」を 7 回タップします。\n" +
                    "      （機種によって場所が少し違います。設定の検索で「ビルド番号」と入力しても見つかります）\n" +
                    "   3. 設定 > 開発者向けオプション >「USB デバッグ」をオンにします。\n" +
                    "   4. スマホに許可の確認が出たら「許可」をタップします。"));
                Info(L("연결을 기다리는 중입니다… (그만두려면 창을 닫으세요)",
                       "Waiting for the phone… (close this window to stop)",
                       "接続を待っています…（やめるときはこのウィンドウを閉じてください）"));
            }
            await Task.Delay(2000);
        }

        var model = Shell("getprop ro.product.model").Trim();
        var release = Shell("getprop ro.build.version.release").Trim();
        int.TryParse(Shell("getprop ro.build.version.sdk").Trim(), out sdk);
        Good(L($"연결됨: {model} (안드로이드 {release})", $"Connected: {model} (Android {release})", $"接続しました: {model}（Android {release}）"));
        if (sdk > 0 && sdk < 26)
        {
            Bad(L("MuseDive는 안드로이드 8.0 이상이 필요합니다.", "MuseDive needs Android 8.0 or later.", "MuseDive には Android 8.0 以降が必要です。"));
            return false;
        }
        return true;
    }

    // ---------- 4. MuseDive ----------

    record Release(Version Version, string ApkName, string ApkUrl, string SumsUrl);

    static async Task<bool> InstallMuseDive()
    {
        var installed = InstalledVersion(MuseDivePackage);
        var latest = await FindLatestRelease();

        if (installed != null)
        {
            Good(L($"MuseDive {installed} 설치돼 있음", $"MuseDive {installed} is installed", $"MuseDive {installed} はインストール済みです"));
            if (latest != null && latest.Version > installed
                && Ask(L($"새 버전 {latest.Version}이 있습니다. 업데이트할까요? (페어링 정보는 그대로 유지됩니다)",
                         $"Version {latest.Version} is available. Update? (the pairing is kept)",
                         $"新しいバージョン {latest.Version} があります。更新しますか？（ペアリング情報はそのまま残ります）"), true))
                return await InstallApk(latest);
            return true;
        }
        if (latest == null)
        {
            Bad(L($"GitHub에서 MuseDive를 찾지 못했습니다. 인터넷 연결을 확인하거나 직접 설치하세요: {ReleasesPage}",
                  $"Could not reach MuseDive's releases. Check the connection or install it yourself: {ReleasesPage}",
                  $"GitHub から MuseDive を取得できませんでした。接続を確認するか、手動でインストールしてください: {ReleasesPage}"));
            return false;
        }
        Info(L("MuseDive는 notef-neighbor가 만든 커뮤니티 앱입니다(Meta 공식 앱이 아님).",
               "MuseDive is a community app by notef-neighbor (not made by Meta).",
               "MuseDive は notef-neighbor が作ったコミュニティアプリです（Meta の公式アプリではありません）。"));
        Info(L($"공식 GitHub 릴리스에서 {latest.ApkName}을(를) 받아 체크섬을 확인한 뒤 설치합니다.",
               $"It downloads {latest.ApkName} from the official GitHub release, checks its checksum and installs it.",
               $"公式の GitHub リリースから {latest.ApkName} をダウンロードし、チェックサムを確認してからインストールします。"));
        if (!Ask(L("MuseDive를 설치할까요?", "Install MuseDive?", "MuseDive をインストールしますか？"), true)) return false;
        return await InstallApk(latest);
    }

    static async Task<Release?> FindLatestRelease()
    {
        try
        {
            using var json = JsonDocument.Parse(await Http.GetStringAsync(LatestRelease));
            var root = json.RootElement;
            if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)) return null;
            string? apkName = null, apkUrl = null, sumsUrl = null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                // Only files of the official repository's releases.
                if (!url.StartsWith(ReleaseDownloads, StringComparison.Ordinal)) continue;
                if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) { apkName = name; apkUrl = url; }
                if (name == "SHA256SUMS") sumsUrl = url;
            }
            return apkName != null && apkUrl != null && sumsUrl != null ? new Release(version, apkName, apkUrl, sumsUrl) : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
        {
            return null;
        }
    }

    static async Task<bool> InstallApk(Release release)
    {
        Directory.CreateDirectory(Home);
        var apk = Path.Combine(Home, Path.GetFileName(release.ApkName));
        try
        {
            await Download(release.ApkUrl, apk);
            var sums = await Http.GetStringAsync(release.SumsUrl);
            var expected = sums.Split('\n')
                .Select(line => line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length == 2 && parts[1].TrimStart('*').Trim() == release.ApkName)
                .Select(parts => parts[0].ToLowerInvariant())
                .FirstOrDefault();
            string actual;
            using (var file = File.OpenRead(apk)) actual = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
            if (expected == null || expected != actual)
            {
                Bad(L("내려받은 MuseDive의 체크섬이 릴리스에 공개된 값과 다릅니다. 안전을 위해 설치하지 않습니다.",
                      "The downloaded MuseDive does not match the published checksum. Not installing it.",
                      "ダウンロードした MuseDive のチェックサムが公開値と一致しません。安全のためインストールしません。"));
                return false;
            }
            Good(L("체크섬 확인 완료", "Checksum verified", "チェックサムを確認しました"));

            Info(L("폰에 설치하는 중입니다… 폰에 'Play 프로텍트' 창이 뜨면 '설치' 또는 '무시하고 설치'를 누르세요.",
                   "Installing on the phone… If Play Protect asks, choose Install anyway.",
                   "スマホにインストールしています… 「Play プロテクト」の確認が出たら「インストール」を選んでください。"));
            var output = Exec(adb, $"-s {serial} install -r \"{apk}\"", TimeSpan.FromMinutes(3));
            if (output.Contains("Success", StringComparison.Ordinal))
            {
                Good(L($"MuseDive {release.Version} 설치 완료", $"MuseDive {release.Version} installed", $"MuseDive {release.Version} をインストールしました"));
                return true;
            }
            if (output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.Ordinal))
                Bad(L("폰에 서명이 다른 MuseDive(개발판)가 있어서 설치할 수 없습니다. 지우면 페어링도 지워지므로, 직접 지운 뒤 다시 실행하세요.",
                      "A MuseDive build with another signature is installed. Removing it erases its pairing; remove it yourself, then run this again.",
                      "署名の異なる MuseDive（開発版）が入っているためインストールできません。削除するとペアリングも消えるので、ご自身で削除してから再実行してください。"));
            else
                Bad(L($"설치하지 못했습니다: {output.Trim()}", $"Install failed: {output.Trim()}", $"インストールできませんでした: {output.Trim()}"));
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            Bad(L($"MuseDive를 내려받지 못했습니다. ({e.Message})", $"Could not download MuseDive. ({e.Message})", $"MuseDive をダウンロードできませんでした。({e.Message})"));
            return false;
        }
        finally
        {
            File.Delete(apk);
        }
    }

    static Version? InstalledVersion(string package)
    {
        foreach (var line in Shell($"dumpsys package {package}").Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("versionName=", StringComparison.Ordinal)
                && Version.TryParse(trimmed["versionName=".Length..].Split(' ')[0], out var version))
                return version;
        }
        return null;
    }

    static bool IsInstalled(string package) =>
        Shell($"pm list packages {package}").Split('\n').Any(line => line.Trim() == $"package:{package}");

    // ---------- 5. Muse ----------

    static async Task CheckMuse()
    {
        if (IsInstalled(MusePackage))
        {
            Good(L("Muse 앱 설치돼 있음", "The Muse app is installed", "Muse アプリはインストール済みです"));
            return;
        }
        Info(L("폰에 Meta의 Muse 앱이 없습니다. 폰에서 Play 스토어의 Muse 페이지를 엽니다. 설치해 주세요.",
               "Meta's Muse app is not installed. Opening its Play Store page on the phone; please install it.",
               "Meta の Muse アプリが入っていません。スマホで Play ストアの Muse のページを開きます。インストールしてください。"));
        Shell($"am start -a android.intent.action.VIEW -d market://details?id={MusePackage}");
        Info(L("설치를 기다리는 중입니다…", "Waiting for the install…", "インストールを待っています…"));
        while (!IsInstalled(MusePackage)) await Task.Delay(3000);
        Good(L("Muse 앱 설치됨", "The Muse app is installed", "Muse アプリをインストールしました"));
        Info(L("Muse 앱을 열어 Meta 계정으로 로그인하고 처음 안내를 마치세요.",
               "Open Muse, sign in with your Meta account and finish its first steps.",
               "Muse アプリを開き、Meta アカウントでログインして最初の案内を終えてください。"));
        WaitEnter(L("끝났으면 Enter를 누르세요.", "Press Enter when done.", "終わったら Enter キーを押してください。"));
    }

    // ---------- 6. MuseDive settings ----------

    static bool AccessibilityOn() =>
        Shell("settings get secure enabled_accessibility_services").Contains(MuseDivePackage, StringComparison.Ordinal);

    /// MuseDive starts its link service only after pairing and Start.
    static bool LinkRunning() =>
        Shell($"dumpsys activity services {MuseDivePackage}").Contains(".link.MuseLinkService", StringComparison.Ordinal);

    /// Returns true when MuseDive is already paired and running.
    static async Task<bool> PrepareMuseDive()
    {
        if (AccessibilityOn() && LinkRunning())
        {
            Good(L("MuseDive가 이미 Muse와 연결돼 실행 중입니다.", "MuseDive is already linked to Muse and running.", "MuseDive はすでに Muse とつながって動いています。"));
            return true;
        }

        Shell($"monkey -p {MuseDivePackage} -c android.intent.category.LAUNCHER 1");
        Info(L("폰에서 MuseDive를 열었습니다. 화면 안내를 따라 진행하세요. (앱 글자는 영어나 일본어로 나올 수 있습니다)",
               "MuseDive is open on the phone. Follow its steps:",
               "スマホで MuseDive を開きました。画面の案内に沿って進めてください。"));
        Console.WriteLine(L(
            "   1. 안내를 읽고 동의(Agree / 同意)를 누릅니다.\n" +
            "   2. 접근성: 설정 > 접근성 > 설치된 앱 > MuseDive를 켭니다.\n" +
            "   3. 마이크와 알림을 허용합니다.\n" +
            "   4. 배터리: '제한 없음' 또는 '최적화 안 함'을 고릅니다.\n" +
            "   5. 'Pair with Muse'(Muse とペアリング) 화면이 나오면 거기서 멈춥니다.",
            "   1. Read and tap Agree.\n" +
            "   2. Accessibility: turn on MuseDive.\n" +
            "   3. Allow the microphone and notifications.\n" +
            "   4. Battery: choose Unrestricted / Don't optimise.\n" +
            "   5. Stop at the Pair with Muse screen.",
            "   1. 説明を読んで「同意」をタップします。\n" +
            "   2. ユーザー補助: 設定 > ユーザー補助 > インストール済みアプリ > MuseDive をオンにします。\n" +
            "   3. マイクと通知を許可します。\n" +
            "   4. バッテリー:「制限なし」または「最適化しない」を選びます。\n" +
            "   5. 「Muse とペアリング」の画面が出たら、そこで止めます。"));
        if (sdk >= 33)
            Info(L("안드로이드 13 이상에서 접근성 스위치가 눌리지 않으면: 설정 > 애플리케이션 > MuseDive > 오른쪽 위 ⋮ > '제한된 설정 허용' 후 다시 켜세요.",
                   "On Android 13 or later, if the switch is greyed out: Settings > Apps > MuseDive > ⋮ > Allow restricted settings.",
                   "Android 13 以降でスイッチを押せない場合: 設定 > アプリ > MuseDive > 右上の ⋮ >「制限付き設定を許可」をタップしてから、もう一度オンにしてください。"));
        if (!AccessibilityOn())
        {
            Info(L("접근성에서 MuseDive가 켜지기를 기다리는 중입니다…", "Waiting for MuseDive's accessibility service…", "ユーザー補助で MuseDive がオンになるのを待っています…"));
            while (!AccessibilityOn()) await Task.Delay(2000);
        }
        Good(L("접근성 켜짐", "Accessibility is on", "ユーザー補助がオンになりました"));
        WaitEnter(L("'Pair with Muse' 화면까지 왔으면 Enter를 누르세요.", "Press Enter at the Pair with Muse screen.", "「Muse とペアリング」の画面まで来たら Enter キーを押してください。"));
        return false;
    }

    // ---------- 7. Pairing ----------

    static async Task<bool> Pair()
    {
        Shell($"monkey -p {MusePackage} -c android.intent.category.LAUNCHER 1");
        Info(L("폰에서 Muse 앱을 열었습니다. 왼쪽 위 메뉴 > 설정 > 기기 > 개발자 모드의 '커뮤니티 기기 허용'을 켜세요.",
               "Muse is open on the phone. Menu > Settings > Devices > turn on Allow community devices.",
               "スマホで Muse アプリを開きました。左上のメニュー > 設定 > Devices > Developer mode の「Allow community devices」をオンにしてください。"));
        WaitEnter(L("켰으면 Enter를 누르세요.", "Press Enter when it is on.", "オンにしたら Enter キーを押してください。"));

        Shell($"am start -a android.intent.action.VIEW -d {TokenPage}");
        Info(L("폰 브라우저에서 Muse Gadgets 페이지를 열었습니다. SDK 토큰을 만들어 복사하세요.",
               "The Muse Gadgets page is open in the phone's browser. Create an SDK token and copy it.",
               "スマホのブラウザで Muse Gadgets のページを開きました。SDK トークンを作ってコピーしてください。"));
        Console.WriteLine(L(
            "   1. Muse와 같은 Meta 계정으로 로그인합니다.\n" +
            "   2. 새 토큰을 만들고 복사합니다. (mgst_ 로 시작합니다)",
            "   1. Sign in with the same Meta account as Muse.\n" +
            "   2. Create a token and copy it (it starts with mgst_).",
            "   1. Muse と同じ Meta アカウントでログインします。\n" +
            "   2. 新しいトークンを作ってコピーします。（mgst_ で始まります）"));
        Warn(L("토큰은 비밀번호와 같습니다. PC나 채팅에 붙여 넣지 마세요. 이 도우미도 토큰을 묻지 않습니다.",
               "The token is like a password. Do not paste it on the PC or in a chat. This setup never asks for it.",
               "トークンはパスワードと同じです。PC やチャットに貼り付けないでください。このセットアップもトークンを尋ねません。"));
        WaitEnter(L("토큰을 복사했으면 Enter를 누르세요.", "Press Enter once the token is copied.", "トークンをコピーしたら Enter キーを押してください。"));

        var stayOn = Shell("settings get global stay_on_while_plugged_in").Trim();
        Shell("svc power stayon usb");
        var port = AdbFor(serial, "forward tcp:0 localabstract:gg.neighbor.musedive.setup.v1").Trim();
        if (!ushort.TryParse(port, out _))
        {
            Bad(L($"폰과 연결 통로를 열지 못했습니다: {port}", $"Could not open the connection to the phone: {port}", $"スマホとの通信路を開けませんでした: {port}"));
            return false;
        }
        try
        {
            Console.WriteLine();
            Info(L("이제 폰에서 아래 순서로 진행하세요. (5분 안에, 화면은 꺼지지 않게 해 두었습니다)",
                   "Now on the phone, within five minutes (the screen stays on meanwhile):",
                   "スマホで次の順に進めてください。（5 分以内。その間、画面は消えないようにしてあります）"));
            Console.WriteLine(L(
                $"   1. MuseDive > 'Use Muse on this phone'(このスマホの Muse とつなぐ) > 'Paste and start'(貼り付けて開始)\n" +
                $"   2. MuseDive가 Muse에서 기기를 추가하라고 하면: Muse > 설정 > 기기 > '+' > '{GadgetName}' 선택\n" +
                $"      (안내 글에는 MG-mac이라고 나오지만 {GadgetName}을 고르세요)\n" +
                $"   3. Wi-Fi를 물으면 'Use current connection'을 고릅니다.\n" +
                $"   4. MuseDive로 돌아와 결과를 확인합니다.",
                $"   1. MuseDive > Use Muse on this phone > Paste and start\n" +
                $"   2. When MuseDive asks, open Muse > Settings > Devices > + and choose '{GadgetName}'\n" +
                $"      (MuseDive's text says MG-mac; choose {GadgetName})\n" +
                $"   3. If asked about Wi-Fi, choose Use current connection.\n" +
                $"   4. Return to MuseDive.",
                $"   1. MuseDive >「このスマホの Muse とつなぐ」>「貼り付けて開始」\n" +
                $"   2. MuseDive の案内が出たら: Muse > 設定 > Devices >「+」>「{GadgetName}」を選びます\n" +
                $"      （案内文には MG-mac とありますが、{GadgetName} を選んでください）\n" +
                $"   3. Wi-Fi について聞かれたら「Use current connection」を選びます。\n" +
                $"   4. MuseDive に戻って結果を確認します。"));
            Console.WriteLine();
            using var relay = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, port) { UseShellExecute = false });
            await relay!.WaitForExitAsync();
            return relay.ExitCode == 0;
        }
        finally
        {
            AdbFor(serial, $"forward --remove tcp:{port}");
            if (int.TryParse(stayOn, out _)) Shell($"settings put global stay_on_while_plugged_in {stayOn}");
        }
    }

    static void Finish(bool paired)
    {
        Console.WriteLine();
        if (!paired)
        {
            Bad(L("페어링이 끝나지 않았습니다.", "Pairing did not finish.", "ペアリングは完了しませんでした。"));
            Info(L("MuseDive에서 다시 시도(Try again / もう一度試す)를 누르고, 이 도우미를 다시 실행하세요.",
                   "Tap Try again in MuseDive and run this setup again.",
                   "MuseDive で「もう一度試す」をタップし、このセットアップをもう一度実行してください。"));
            return;
        }
        Good(L("페어링 완료!", "Paired!", "ペアリングが完了しました！"));
        Console.WriteLine(L(
            "   1. MuseDive의 남은 단계를 넘기고 마지막에 'Start'(開始)를 누르세요.\n" +
            "      알림에 'Ready — Muse can use this phone'이 뜨면 준비 끝입니다.\n" +
            "   2. 시험: Muse 앱 채팅에 '내 폰 화면에 뭐가 보이는지 알려 줘'라고 보내 보세요.\n" +
            "   3. USB를 뽑아도 됩니다. 이번에만 켠 USB 디버깅은 끄는 것이 안전합니다(설정 > 개발자 옵션).",
            "   1. Finish MuseDive's last steps and tap Start. The notification says \"Ready — Muse can use this phone\".\n" +
            "   2. Try it: ask Muse \"What is on my phone screen?\"\n" +
            "   3. You can unplug USB. Turn USB debugging off if you turned it on only for this.",
            "   1. MuseDive の残りの手順を進め、最後に「開始」をタップします。\n" +
            "      通知に「Ready — Muse can use this phone」と出たら準備完了です。\n" +
            "   2. 試してみましょう: Muse のチャットで「スマホの画面に何が表示されているか教えて」と送ります。\n" +
            "   3. USB は外して構いません。今回だけオンにした USB デバッグはオフにすると安全です（設定 > 開発者向けオプション）。"));
        var name = Program.RadioName() ?? "";
        if (name.StartsWith("MuseGadget", StringComparison.Ordinal)
            && Ask(L("PC 블루투스 이름을 원래대로 되돌릴까요? (관리자 권한 필요, 다음 재시작 때 적용)",
                     "Restore the PC's Bluetooth name? (administrator, applies at the next restart)",
                     "PC の Bluetooth 名を元に戻しますか？（管理者権限が必要、次回の再起動で反映）"), true))
        {
            if (RunElevated("--restore-bt-name"))
                Good(L("되돌렸습니다. 다음에 Windows를 다시 시작하면 원래 이름으로 돌아갑니다.",
                       "Restored. Windows uses the original name after the next restart.",
                       "元に戻しました。次に Windows を再起動すると元の名前になります。"));
            else
                Warn(L("되돌리지 못했습니다. 나중에 이 프로그램을 관리자 권한으로 '--restore-bt-name'과 함께 실행하세요.",
                       "Not restored. Later, run this program as administrator with --restore-bt-name.",
                       "元に戻せませんでした。後でこのプログラムを管理者として --restore-bt-name 付きで実行してください。"));
        }
    }

    // ---------- helpers ----------

    static HttpClient CreateHttp()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MuseDiveSetup");
        return client;
    }

    static async Task Download(string url, string path)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var file = File.Create(path);
        await response.Content.CopyToAsync(file);
    }

    static string Shell(string command) => AdbFor(serial, $"shell {command}");

    static string AdbFor(string device, string arguments) => Exec(adb, $"-s {device} {arguments}");

    static string Exec(string file, string arguments, TimeSpan? timeout = null)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                // adb shell forwards stdin to the phone, which would swallow what the user types next.
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            })!;
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout ?? TimeSpan.FromSeconds(60))) { process.Kill(); return ""; }
            return output.Result.Replace("\r", "") + error.Result.Replace("\r", "");
        }
        catch (Win32Exception)
        {
            return "";
        }
    }

    static bool Ask(string question, bool yes)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write($" ? {question} {(yes ? "[Y/n]" : "[y/N]")} ");
        Console.ResetColor();
        var answer = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(answer)) return yes;
        // "ㅛ" is Y typed with the Korean keyboard layout.
        return answer.StartsWith("y", StringComparison.OrdinalIgnoreCase) || answer.StartsWith("ㅛ", StringComparison.Ordinal);
    }

    static void WaitEnter(string message)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write($" > {message} ");
        Console.ResetColor();
        Console.ReadLine();
    }

    static void Banner()
    {
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine();
        Console.WriteLine(L(" MuseDive 설치 도우미", " MuseDive setup", " MuseDive セットアップ"));
        Console.ResetColor();
        Console.WriteLine(L(
            " Meta의 Muse가 이 안드로이드 폰을 조작할 수 있도록 MuseDive를 설치하고 연결합니다.\n" +
            " 필요한 것: 안드로이드 폰, USB 케이블, 폰에 설치된(또는 설치할) Muse 앱과 Meta 계정.\n" +
            " 이 PC는 처음 연결할 때 한 번만 필요합니다.",
            " Installs MuseDive and links it so Meta's Muse can use this Android phone.\n" +
            " You need: the phone, a USB cable, and the Muse app with your Meta account.\n" +
            " The PC is needed only once, for the first link.",
            " Meta の Muse がこの Android スマホを操作できるよう、MuseDive をインストールしてつなぎます。\n" +
            " 必要なもの: Android スマホ、USB ケーブル、Muse アプリと Meta アカウント。\n" +
            " この PC が必要なのは最初の接続のときだけです。"));
        Console.WriteLine(L(
            " 언어 바꾸기: 환경 변수 MUSEDIVE_LANG=ko|en|ja",
            " Language: set MUSEDIVE_LANG=ko|en|ja",
            " 言語の切り替え: 環境変数 MUSEDIVE_LANG=ko|en|ja"));
    }

    static void Step(int number, string title)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($" [{number}/{Steps}] {title}");
        Console.ResetColor();
    }

    static void Info(string message) => Console.WriteLine($"   {message}");

    static void Good(string message) => Colored(ConsoleColor.Green, $"   ✓ {message}");

    static void Warn(string message) => Colored(ConsoleColor.Yellow, $"   ! {message}");

    static void Bad(string message) => Colored(ConsoleColor.Red, $"   ✗ {message}");

    static void Colored(ConsoleColor color, string message)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(message);
        Console.ResetColor();
    }
}
