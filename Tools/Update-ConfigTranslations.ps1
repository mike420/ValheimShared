<#
.SYNOPSIS
Writes the translation keys for a mod's settings into its English translation file, so the Mod Settings panel can show
them in other languages, and reports what each other language is still missing.

.DESCRIPTION
Reads the .cfg file the game wrote for the mod (run the game once after changing a setting so it is up to date) and,
for every setting, adds or updates in <TranslationsDir>\English\<FileName>:
  cfg_<mod>_section_<section>             a section's name
  cfg_<mod>_<section>_<key>               a setting's name
  cfg_<mod>_<section>_<key>_desc          its description
  cfg_<mod>_<section>_<key>_opt_<value>   each dropdown choice (enums and lists of values)
Keys starting cfg_<mod>_ that no longer match a setting are removed from the English file. Other keys in the file are
left as they are. The other language folders are only checked, unless -Prune is given, which also removes their stale
cfg_<mod>_ keys. The key names must match Shared/ModSettings/ConfigText.cs.

.EXAMPLE
.\Update-ConfigTranslations.ps1 -ConfigFile "D:\...\BepInEx\config\MagicMike.AuroraBorealis.cfg" -TranslationsDir ..\..\AuroraBorealis\Assets\Translations -FileName AuroraBorealis.json
#>
param(
	[Parameter(Mandatory = $true)][string]$ConfigFile,
	[Parameter(Mandatory = $true)][string]$TranslationsDir,
	[Parameter(Mandatory = $true)][string]$FileName,
	# The <mod> part of the keys; by default the .cfg's name without "MagicMike." (the plugin GUID)
	[string]$ModId,
	# Settings to leave out, as "Section/Key" (section without its number), e.g. hidden ones
	[string[]]$Exclude = @(),
	[switch]$Prune
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
# .NET's file calls resolve relative paths against the process's folder, not PowerShell's
$ConfigFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ConfigFile)
$TranslationsDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TranslationsDir)

function Get-Slug([string]$text) {
	return ([regex]::Replace($text.ToLowerInvariant(), '[^a-z0-9]+', '_')).Trim('_')
}

function Read-Words([string]$path) {
	$words = [ordered]@{}
	if (-not (Test-Path -LiteralPath $path)) { return $words }
	$json = [IO.File]::ReadAllText($path, $utf8)
	foreach ($m in [regex]::Matches($json, '"((?:[^"\\]|\\.)*)"\s*:\s*"((?:[^"\\]|\\.)*)"')) {
		$words[(ConvertFrom-JsonText $m.Groups[1].Value)] = ConvertFrom-JsonText $m.Groups[2].Value
	}
	return $words
}

function ConvertFrom-JsonText([string]$text) {
	return [regex]::Replace($text, '\\(u[0-9a-fA-F]{4}|.)', {
		param($m)
		$e = $m.Groups[1].Value
		switch -CaseSensitive ($e[0]) {
			'n' { "`n" }
			't' { "`t" }
			'r' { "`r" }
			'u' { [string][char][Convert]::ToInt32($e.Substring(1), 16) }
			default { $e }
		}
	})
}

function ConvertTo-JsonText([string]$text) {
	$text = $text.Replace('\', '\\').Replace('"', '\"').Replace("`r", '\r').Replace("`n", '\n').Replace("`t", '\t')
	return [regex]::Replace($text, '[\x00-\x1f]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
}

function Write-Words([string]$path, $words) {
	$lines = @()
	foreach ($key in $words.Keys) { $lines += '  "' + (ConvertTo-JsonText $key) + '": "' + (ConvertTo-JsonText $words[$key]) + '"' }
	$body = if ($lines.Count -gt 0) { "{`n" + ($lines -join ",`n") + "`n}`n" } else { "{`n}`n" }
	New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
	[IO.File]::WriteAllText($path, $body, $utf8)
}

# --- Read the settings from the .cfg ---

if (-not $ModId) {
	$ModId = [IO.Path]::GetFileNameWithoutExtension($ConfigFile) -replace '^MagicMike\.', ''
}
$ModId = Get-Slug $ModId
$prefix = "cfg_${ModId}_"
$found = [ordered]@{}
$section = $null
$description = @()
$choices = $null
$type = $null
$flags = $false

foreach ($line in [IO.File]::ReadAllLines($ConfigFile, $utf8)) {
	if ($line -match '^\s*\[(.+)\]\s*$') {
		# Jotunn's BindConfigInOrder numbers the sections ("2 - Aurora"); the number is left out of the keys
		$section = $Matches[1] -replace '^\s*\d+\s*-\s*', ''
		$description = @(); $choices = $null; $type = $null; $flags = $false
		if (-not $found.Contains("${prefix}section_$(Get-Slug $section)")) { $found["${prefix}section_$(Get-Slug $section)"] = $section }
		continue
	}
	if ($null -eq $section) { continue }
	if ($line.StartsWith('##')) { $description += ($line -replace '^## ?', ''); continue }
	if ($line -match '^# Setting type: (.+)$') { $type = $Matches[1].Trim(); continue }
	if ($line -match '^# Acceptable values: (.+)$') { $choices = $Matches[1].Split(',') | ForEach-Object { $_.Trim() }; continue }
	if ($line -match '^# Multiple values can be set') { $flags = $true; continue }
	if ($line.StartsWith('#')) { continue }
	if ($line -match '^\s*([^=]+?)\s*=') {
		$key = $Matches[1]
		# Entries without a type are BepInEx keeping values of settings the mod no longer binds
		if ($type -and $Exclude -notcontains "$section/$key") {
			$base = $prefix + (Get-Slug $section) + '_' + (Get-Slug $key)
			$found[$base] = $key
			# Jotunn adds "[Synced with Server]" to every description; the panel shows that its own way
			$text = (($description -join "`n") -replace '\s*\[(Not )?Synced with Server\]\s*$', '').Trim()
			if ($text) { $found["${base}_desc"] = $text }
			# Key bindings and flags enums are not dropdowns in the panel
			if ($choices -and -not $flags -and $type -ne 'KeyCode' -and $type -ne 'KeyboardShortcut') {
				foreach ($choice in $choices) { $found["${base}_opt_$(Get-Slug $choice)"] = $choice }
			}
		}
		$description = @(); $choices = $null; $type = $null; $flags = $false
	}
}

if ($found.Count -eq 0) { throw "No settings found in $ConfigFile" }

# --- Update the English file ---

$englishPath = Join-Path (Join-Path $TranslationsDir 'English') $FileName
$english = Read-Words $englishPath
$updated = [ordered]@{}
$added = 0; $changed = 0; $removed = 0
foreach ($key in $english.Keys) {
	if (-not $key.StartsWith($prefix)) { $updated[$key] = $english[$key] }
	elseif (-not $found.Contains($key)) { $removed++ }
}
foreach ($key in $found.Keys) {
	if (-not $english.Contains($key)) { $added++ }
	elseif ($english[$key] -cne $found[$key]) { $changed++ }
	$updated[$key] = $found[$key]
}
Write-Words $englishPath $updated
Write-Host "English: $($found.Count) setting keys ($added added, $changed changed, $removed removed) in $englishPath"
if ($changed -gt 0) { Write-Host "  Changed English text: check those keys in the other languages too." -ForegroundColor Yellow }

# --- Check the other languages ---

foreach ($folder in Get-ChildItem -LiteralPath $TranslationsDir -Directory | Where-Object Name -ne 'English') {
	$path = Join-Path $folder.FullName $FileName
	$words = Read-Words $path
	$missing = @($found.Keys | Where-Object { -not $words.Contains($_) })
	$stale = @($words.Keys | Where-Object { $_.StartsWith($prefix) -and -not $found.Contains($_) })
	if ($Prune -and $stale.Count -gt 0) {
		foreach ($key in $stale) { $words.Remove($key) }
		Write-Words $path $words
	}
	$note = if ($stale.Count -gt 0) { if ($Prune) { ", $($stale.Count) stale removed" } else { ", $($stale.Count) stale (-Prune removes them)" } } else { '' }
	Write-Host ("{0}: {1} of {2} translated{3}" -f $folder.Name, ($found.Count - $missing.Count), $found.Count, $note)
}
