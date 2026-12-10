# Franklin : L'Empire - installateur (voir README.md)
# Ce fichier reste en ASCII (sans accents) : Windows PowerShell 5.1 lit mal l'UTF-8 sans BOM.
param(
    [string]$GtaPath,          # dossier de GTA V, si la detection automatique echoue
    [switch]$SansInterieurs    # n'installe pas les interieurs (200 Mo)
)

& {
param($GtaPath, $SansInterieurs)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Repo  = 'Mateo-enzoPerrot/franklin-empire'
$Cache = Join-Path $env:TEMP 'FranklinEmpire'
$GitHub = 'https://github.com'
# Versions figees et verifiees par SHA256 : elles ne changent pas dans le dos des joueurs.
$Deps = @(
    @{ Nom = 'ScriptHookVDotNet 3.7.0-nightly.206'
       Url = "$GitHub/scripthookvdotnet/scripthookvdotnet-nightly/releases/download/v3.7.0-nightly.206/ScriptHookVDotNet-v3.7.0-nightly.206.zip"
       Sha = 'a5fb7dcb7e981eeec2a9885cfdb02ef6fb7a09b64e9dd59ec23fe746499b922a'
       Present = @('ScriptHookVDotNet3.dll')
       Fichiers = @{ 'ScriptHookVDotNet-Loader.asi' = ''; 'ScriptHookVDotNet.dll' = ''; 'ScriptHookVDotNet.ini' = ''
                     'ScriptHookVDotNet2.dll' = ''; 'ScriptHookVDotNet3.dll' = '' } },
    @{ Nom = 'LemonUI 2.2'
       Url = "$GitHub/LemonUIbyLemon/LemonUI/releases/download/v2.2/LemonUI.zip"
       Sha = 'ef95724eaa3389f02d44a4c87bd9b21e4626ebf34201167b0abeba84ef810ed6'
       Present = @('scripts\LemonUI.SHVDN3.dll')
       Fichiers = @{ 'SHVDN3/LemonUI.SHVDN3.dll' = 'scripts' } },
    # 2.1.0 obligatoire : la 3.x n'est pas compatible avec FranklinEmpirePhone (API SHVDN v2)
    @{ Nom = 'iFruitAddon2 2.1.0'
       Url = "$GitHub/Bob74/iFruitAddon2/releases/download/v2.1.0/iFruitAddon2-2.1.0.zip"
       Sha = '5578389393df3e5e4ead684ee8baffb4614bd36d0d000b6edabf9e0be2580a4d'
       Present = @('scripts\iFruitAddon2.dll')
       Fichiers = @{ 'iFruitAddon2.dll' = 'scripts' } }
)

function Write-Etape($t)  { Write-Host "`n== $t" -ForegroundColor Cyan }
function Write-Ok($t)     { Write-Host "   [ok] $t" -ForegroundColor Green }
function Write-Alerte($t) { Write-Host "   [!]  $t" -ForegroundColor Yellow }

function Find-Gta {
    $c = @()
    Get-ChildItem "$env:ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item" -ErrorAction SilentlyContinue | ForEach-Object {
        try { $m = Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json; if ($m.DisplayName -like 'Grand Theft Auto V*') { $c += $m.InstallLocation } } catch {}
    }
    foreach ($k in 'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V', 'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\GTAV') {
        $p = Get-ItemProperty $k -ErrorAction SilentlyContinue
        if ($p) { $c += $p.InstallFolder; $c += $p.InstallFolderSteam }
    }
    $steam = (Get-ItemProperty 'HKCU:\SOFTWARE\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $vdf = "$steam\steamapps\libraryfolders.vdf"
    if ($steam -and (Test-Path $vdf)) {
        [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"') | ForEach-Object {
            $c += ($_.Groups[1].Value -replace '\\\\', '\') + '\steamapps\common\Grand Theft Auto V'
        }
    }
    $c | Where-Object { $_ -and (Test-Path -LiteralPath "$_\GTA5.exe") } | Select-Object -First 1
}

function Get-Fichier($url, $nom, $sha, $taille) {
    $f = Join-Path $Cache $nom
    $bon = { (Test-Path $f) -and (-not $sha -or (Get-FileHash $f -Algorithm SHA256).Hash -eq $sha) -and (-not $taille -or (Get-Item $f).Length -eq $taille) }
    if (-not (& $bon)) {
        Write-Host "   telechargement de $nom ..."
        Invoke-WebRequest $url -OutFile $f -UseBasicParsing
        if (-not (& $bon)) { Remove-Item $f -Force; throw "$nom : le fichier telecharge n'est pas celui attendu. Rien n'a ete installe depuis ce fichier." }
    }
    $f
}

# Extrait une entree de zip vers un fichier, en creant le dossier
function Expand-Entree($entree, $dest) {
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entree, $dest, $true)
}

function Install-ScriptHookV {
    if ((Test-Path "$Gta\ScriptHookV.dll") -and ((Test-Path "$Gta\dinput8.dll") -or (Test-Path "$Gta\dinput8.dll.off"))) { Write-Ok 'ScriptHookV deja la'; return }
    # Son auteur interdit de le redistribuer et son site bloque les scripts : l'utilisateur le telecharge lui-meme.
    $dl = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders').'{374DE290-123F-4565-9164-39C4925E467B}'
    if (-not $dl) { $dl = "$env:USERPROFILE\Downloads" }
    Write-Alerte 'ScriptHookV doit etre telecharge a la main : la page va s''ouvrir.'
    Write-Host   "        Clique sur Download et enregistre le zip dans $dl (sans le decompresser)."
    Start-Process 'http://www.dev-c.com/gtav/scripthookv/'
    while ($true) {
        if ((Read-Host '        Appuie sur Entree quand c''est telecharge (ou tape q pour quitter)') -eq 'q') { throw 'Installation annulee.' }
        foreach ($z in Get-ChildItem "$dl\ScriptHookV_*.zip" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending) {
            $zip = [IO.Compression.ZipFile]::OpenRead($z.FullName)
            try {
                $e = @($zip.Entries | Where-Object { $_.FullName -match '^bin[\\/](ScriptHookV|dinput8)\.dll$' })
                if ($e.Count -eq 2) {
                    foreach ($x in $e) { Expand-Entree $x "$Gta\$($x.Name)" }
                    Write-Ok "ScriptHookV installe depuis $($z.Name)"; return
                }
            } finally { $zip.Dispose() }
        }
        Write-Alerte "Je ne trouve pas ScriptHookV_*.zip dans $dl."
    }
}

# Lecture / modification de common/data/dlclist.xml dans une archive RPF7 non chiffree (celles qu'OpenIV met dans mods\).
$RpfSource = @'
using System; using System.IO; using System.IO.Compression; using System.Text;
public class FranklinRpf {
    readonly string path; byte[] toc; int count, names; long entryPos;
    public string Xml;
    public FranklinRpf(string p) {
        path = p;
        using (var f = File.OpenRead(p)) using (var r = new BinaryReader(f)) {
            if (r.ReadUInt32() != 0x52504637) throw new Exception("ce n'est pas une archive RPF7");
            count = r.ReadInt32(); names = (int)(r.ReadUInt32() & 0x0FFFFFFF);
            if (r.ReadUInt32() != 0x4E45504F) throw new Exception("archive chiffree (pas creee par OpenIV)");
            toc = r.ReadBytes(count * 16 + names);
            int cur = 0;
            foreach (var part in new[] { "common", "data", "dlclist.xml" }) cur = Child(cur, part);
            entryPos = 16 + cur * 16L;
            int o = cur * 16;
            int size = U24(o + 2), off = U24(o + 5); int full = BitConverter.ToInt32(toc, o + 8);
            if (BitConverter.ToUInt32(toc, o + 12) != 0) throw new Exception("dlclist.xml est chiffre");
            f.Position = (long)off * 512;
            byte[] data = r.ReadBytes(size == 0 ? full : size);
            if (size != 0) using (var d = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress)) using (var m = new MemoryStream()) { d.CopyTo(m); data = m.ToArray(); }
            Xml = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        }
    }
    int U24(int o) { return toc[o] | toc[o + 1] << 8 | toc[o + 2] << 16; }
    string Name(int e, bool dir) {
        int o = count * 16 + (dir ? BitConverter.ToInt32(toc, e * 16) : BitConverter.ToUInt16(toc, e * 16)), n = o;
        while (toc[n] != 0) n++;
        return Encoding.ASCII.GetString(toc, o, n - o);
    }
    int Child(int dir, string name) {
        int start = BitConverter.ToInt32(toc, dir * 16 + 8), n = BitConverter.ToInt32(toc, dir * 16 + 12);
        for (int i = start; i < start + n; i++) {
            bool isDir = BitConverter.ToUInt32(toc, i * 16 + 4) == 0x7FFFFF00;
            if (Name(i, isDir).ToLowerInvariant() == name) return i;
        }
        throw new Exception(name + " introuvable dans l'archive");
    }
    // Ajoute le nouveau contenu a la fin, puis seulement apres fait pointer l'entree dessus :
    // une coupure en cours de route laisse l'ancienne version intacte.
    public void Write(string xml) {
        byte[] raw = new UTF8Encoding(false).GetBytes(xml), data;
        using (var m = new MemoryStream()) { using (var d = new DeflateStream(m, CompressionMode.Compress, true)) d.Write(raw, 0, raw.Length); data = m.ToArray(); }
        using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            long pos = (f.Length + 511) / 512 * 512; long block = pos / 512;
            if (block >= 0x800000) throw new Exception("archive trop grosse");
            byte[] pad = new byte[(512 - data.Length % 512) % 512];
            f.Position = pos; f.Write(data, 0, data.Length); f.Write(pad, 0, pad.Length); f.Flush(true);
            byte[] e = new byte[10]; // taille (3), position (3), taille reelle (4)
            for (int i = 0; i < 3; i++) { e[i] = (byte)(data.Length >> 8 * i); e[3 + i] = (byte)(block >> 8 * i); }
            BitConverter.GetBytes(raw.Length).CopyTo(e, 6);
            f.Position = entryPos + 2; f.Write(e, 0, e.Length); f.Flush(true);
        }
    }
}
'@

function Get-DlcManquants($packs) {
    $rpf = New-Object FranklinRpf "$Gta\mods\update\update.rpf"
    $xml = New-Object Xml.XmlDocument; $xml.PreserveWhitespace = $true; $xml.LoadXml($rpf.Xml)
    $deja = @($xml.SelectNodes('/SMandatoryPacksData/Paths/Item') | ForEach-Object { $_.InnerText.Trim().TrimEnd('/').ToLower() })
    @{ Rpf = $rpf; Xml = $xml; Manquants = @($packs | Where-Object { $deja -notcontains "dlcpacks:/$($_.ToLower())" }) }
}

function Install-Interieurs($asset) {
    if (-not (Test-Path "$Gta\OpenIV.asi") -and -not (Test-Path "$Gta\OpenIV.asi.off")) {
        Write-Alerte 'OpenIV.asi manque. Installe OpenIV (la page va s''ouvrir), puis dans OpenIV :'
        Write-Host   '        GTA V > Tools > ASI Manager > installe "OpenIV.ASI", et cree le dossier mods.'
        Start-Process 'https://openiv.com/'
        Read-Host '        Appuie sur Entree quand c''est fait' | Out-Null
        if (-not (Test-Path "$Gta\OpenIV.asi")) { Write-Alerte 'OpenIV.asi toujours absent : interieurs NON installes. Relance le script plus tard.'; return $false }
    }
    $oiv = Get-Fichier $asset.browser_download_url $asset.name $null $asset.size
    $zip = [IO.Compression.ZipFile]::OpenRead($oiv)
    try {
        $dlc = @($zip.Entries | Where-Object { $_.FullName -match '^content[\\/][^\\/]+[\\/]dlc\.rpf$' })
        if (-not $dlc) { throw 'Aucun interieur dans le .oiv.' }
        $packs = @($dlc | ForEach-Object { ($_.FullName -split '[\\/]')[1] })
        # On lit l'archive avant de copier quoi que ce soit
        try { $etat = Get-DlcManquants $packs } catch { $etat = $null; $raison = $_.Exception.GetBaseException().Message }
        if (-not $etat) {
            Write-Alerte "mods\update\update.rpf n'est pas modifiable par ce script ($raison)."
            Write-Host   '        Dans OpenIV : Tools > Package Installer > choisis ce fichier > Install > "mods" folder :'
            Write-Host   "        $oiv" -ForegroundColor White
            $exe = "$env:LOCALAPPDATA\New Technology Studio\Apps\OpenIV\OpenIV.exe"
            if (Test-Path $exe) { Start-Process $exe }
            Read-Host '        Appuie sur Entree quand c''est fait' | Out-Null
            try { $etat = Get-DlcManquants $packs } catch { Write-Alerte 'Impossible de verifier les interieurs.'; return $false }
            $absents = @($packs | Where-Object { -not (Test-Path "$Gta\mods\update\x64\dlcpacks\$_\dlc.rpf") })
            return (-not $etat.Manquants -and -not $absents)
        }
        for ($i = 0; $i -lt $dlc.Count; $i++) {
            $dest = "$Gta\mods\update\x64\dlcpacks\$($packs[$i])\dlc.rpf"
            if ((Test-Path $dest) -and (Get-Item $dest).Length -eq $dlc[$i].Length) { continue }
            Expand-Entree $dlc[$i] $dest
        }
    } finally { $zip.Dispose() }
    Write-Ok "$($packs.Count) interieurs copies"

    if ($etat.Manquants) {
        $sauve = "$Sauvegarde\dlclist.xml"
        [IO.File]::WriteAllText($sauve, $etat.Rpf.Xml)
        $paths = $etat.Xml.SelectSingleNode('/SMandatoryPacksData/Paths')
        foreach ($p in $etat.Manquants) {
            $it = $etat.Xml.CreateElement('Item'); $it.InnerText = "dlcpacks:/$p/"
            [void]$paths.AppendChild($it); [void]$paths.AppendChild($etat.Xml.CreateWhitespace("`r`n"))
        }
        $etat.Rpf.Write($etat.Xml.OuterXml)
        if ((Get-DlcManquants $packs).Manquants) { throw "La liste des DLC n'a pas ete mise a jour. Copie d'origine : $sauve" }
    }
    Write-Ok 'interieurs declares dans la liste des DLC'
    $true
}

# ---------------------------------------------------------------------------
try {
    Write-Host "`nFranklin : L'Empire - installation" -ForegroundColor Magenta

    Write-Etape 'Recherche de GTA V'
    if (-not $GtaPath) { $GtaPath = Find-Gta }
    if (-not $GtaPath) { $GtaPath = (Read-Host '   GTA V introuvable. Colle le chemin de son dossier').Trim('" ') }
    if (-not $GtaPath -or -not (Test-Path -LiteralPath "$GtaPath\GTA5.exe")) { throw "GTA5.exe introuvable dans '$GtaPath'. Il faut GTA V Legacy (pas Enhanced)." }
    $Gta = (Resolve-Path -LiteralPath $GtaPath).ProviderPath.TrimEnd('\')
    Write-Ok "$Gta (version $((Get-Item -LiteralPath "$Gta\GTA5.exe").VersionInfo.FileVersion))"
    if (Get-Process GTA5, OpenIV -ErrorAction SilentlyContinue) { throw 'Ferme GTA V et OpenIV, puis relance.' }
    try { $t = "$Gta\.franklin_test"; [IO.File]::WriteAllText($t, ''); Remove-Item -LiteralPath $t }
    catch { throw 'Pas le droit d''ecrire dans le dossier de GTA. Relance PowerShell en tant qu''administrateur.' }
    New-Item -ItemType Directory -Force $Cache | Out-Null

    Write-Etape 'Copie de tes sauvegardes'
    $docs = [Environment]::GetFolderPath('MyDocuments')
    $Sauvegarde = "$docs\FranklinEmpire_sauvegardes\$(Get-Date -Format yyyyMMdd-HHmmss)"
    New-Item -ItemType Directory -Force $Sauvegarde | Out-Null
    $profils = "$docs\Rockstar Games\GTA V\Profiles"
    if (Test-Path $profils) { Copy-Item $profils $Sauvegarde -Recurse; Write-Ok $Sauvegarde } else { Write-Alerte 'aucune sauvegarde GTA V trouvee' }

    Write-Etape 'Recherche de la derniere version du mod'
    # pas /releases/latest : il ignore les versions marquees "pre-release"
    $release = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases" -UseBasicParsing | ForEach-Object { $_ } | Select-Object -First 1
    if (-not $release) { throw 'Aucune version publiee sur GitHub.' }
    $modAsset = $release.assets | Where-Object name -eq 'FranklinEmpire_mod.zip'
    $oivAsset = $release.assets | Where-Object name -eq 'FranklinEmpire_Interieurs.oiv'
    if (-not $modAsset) { throw "FranklinEmpire_mod.zip manque dans la release $($release.tag_name)." }
    Write-Ok $release.tag_name

    Write-Etape 'Mods necessaires'
    Install-ScriptHookV
    foreach ($d in $Deps) {
        if (-not ($d.Present | Where-Object { -not (Test-Path "$Gta\$_") })) { Write-Ok "$($d.Nom.Split(' ')[0]) deja la (garde tel quel)"; continue }
        $f = Get-Fichier $d.Url ($d.Url -split '/')[-1] $d.Sha
        $zip = [IO.Compression.ZipFile]::OpenRead($f)
        try {
            foreach ($nom in $d.Fichiers.Keys) {
                $e = $zip.Entries | Where-Object { ($_.FullName -replace '\\', '/') -eq $nom }
                if (-not $e) { throw "$nom manque dans $f" }
                Expand-Entree $e (Join-Path (Join-Path $Gta $d.Fichiers[$nom]) $e.Name)
            }
        } finally { $zip.Dispose() }
        Write-Ok "$($d.Nom) installe"
    }
    $arg = "$Gta\args.txt"
    if (-not (Test-Path "$arg.off")) {
        $txt = if (Test-Path $arg) { "$(Get-Content $arg -Raw)".Trim() } else { '' }
        if ($txt -notmatch '(^|\s)-nobattleye(\s|$)') { [IO.File]::WriteAllText($arg, "$txt -nobattleye".Trim()) }
        Write-Ok 'args.txt (-nobattleye)'
    }

    Write-Etape 'Franklin : L''Empire'
    $f = Get-Fichier $modAsset.browser_download_url $modAsset.name $null $modAsset.size
    $zip = [IO.Compression.ZipFile]::OpenRead($f)
    try {
        foreach ($e in $zip.Entries | Where-Object { $_.Name }) {
            $dest = [IO.Path]::GetFullPath("$Gta\$($e.FullName)")
            if (-not $dest.StartsWith("$Gta\", 'OrdinalIgnoreCase')) { throw "Chemin suspect dans le zip : $($e.FullName)" }
            Expand-Entree $e $dest
        }
    } finally { $zip.Dispose() }
    Write-Ok 'mod installe'

    $complet = $true
    if (-not $SansInterieurs) {
        Write-Etape 'Interieurs (planques et labos)'
        if (-not $oivAsset) { throw "FranklinEmpire_Interieurs.oiv manque dans la release $($release.tag_name)." }
        if (-not ('FranklinRpf' -as [type])) { Add-Type -TypeDefinition $RpfSource }
        $complet = Install-Interieurs $oivAsset
    }

    if ($complet) { Write-Host "`nInstallation terminee. Lance GTA V en mode histoire." -ForegroundColor Green }
    else { Write-Host "`nMod installe, mais PAS les interieurs (voir plus haut)." -ForegroundColor Yellow }
    if (Test-Path "$Gta\dinput8.dll.off") { Write-Alerte 'Les mods sont desactives : lance toggle-mods.bat pour les reactiver.' }
    if (Test-Path "$Gta\version.dll") { Write-Alerte 'Autre chargeur de mods detecte (version.dll) : toggle-mods.bat ne le desactive PAS.' }
    Write-Alerte 'Jamais GTA Online avec les mods actifs : lance toggle-mods.bat avant.'
} catch {
    Write-Host "`nECHEC : $($_.Exception.Message)" -ForegroundColor Red
    if ($PSCommandPath) { exit 1 }  # pas avec irm|iex : ca fermerait la fenetre
}
} $GtaPath $SansInterieurs
