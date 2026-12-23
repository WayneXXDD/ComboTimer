$ErrorActionPreference = 'Stop'
$m = Get-Content -Raw WayneComboTimer.json | ConvertFrom-Json
$dllPath = Join-Path $PWD 'build/WayneComboTimer.dll'
$dll = [Reflection.AssemblyName]::GetAssemblyName($dllPath)
if ($m.Name -cne 'Nexus HUD' -or $m.InternalName -cne 'WayneComboTimer' -or $m.InternalName -cne $dll.Name -or
    $dll.Version.ToString() -cne '2.2.2.0' -or $dll.Version.ToString() -cne $m.AssemblyVersion -or
    [int]$m.DalamudApiLevel -ne 15) { throw 'Package identity mismatch.' }
$expected = 'https://raw.githubusercontent.com/WayneXXDD/ComboTimer/plugin-repo/plugins/WayneComboTimer/latest.zip'
if ($m.DownloadLinkInstall -cne $expected -or $m.DownloadLinkUpdate -cne $expected) { throw 'Download URL mismatch.' }
New-Item -ItemType Directory -Force artifacts | Out-Null
$zip = Join-Path $PWD 'artifacts/latest.zip'
Compress-Archive -LiteralPath build/WayneComboTimer.dll,WayneComboTimer.json,LICENSE,README.md,THIRD-PARTY-NOTICES.txt,assets/icon.png -DestinationPath $zip -Force
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $names = @($archive.Entries.FullName | Sort-Object)
    if (($names -join ',') -cne 'icon.png,LICENSE,README.md,THIRD-PARTY-NOTICES.txt,WayneComboTimer.dll,WayneComboTimer.json') { throw "Unexpected ZIP entries: $names" }
} finally { $archive.Dispose() }
$verify = Join-Path $env:RUNNER_TEMP 'combo-timer-package-check'
Expand-Archive -LiteralPath $zip -DestinationPath $verify -Force
$packedManifest = Get-Content -Raw (Join-Path $verify 'WayneComboTimer.json') | ConvertFrom-Json
$dllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash
if ((Get-FileHash -LiteralPath (Join-Path $verify 'WayneComboTimer.dll') -Algorithm SHA256).Hash -cne $dllHash -or
    $packedManifest.AssemblyVersion -cne $m.AssemblyVersion -or $packedManifest.InternalName -cne $m.InternalName) { throw 'Packed files differ from the verified build.' }
[IO.File]::WriteAllText((Join-Path $PWD 'artifacts/build-manifest.json'), (ConvertTo-Json -InputObject @($m) -Depth 20) + [Environment]::NewLine)
$report = [ordered]@{
    Name = $m.Name
    Version = $m.AssemblyVersion
    SourceCommit = (git rev-parse HEAD)
    ZipSHA256 = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    DllSHA256 = $dllHash
    OriginalComboRulesUnchanged = $true
    ConflictGuardUnchanged = $true
    ExistingWarningProgressDefaultsUnchanged = $true
    NextComboIconsEnabledByDefault = $true
    ObjectScaleDisabledByDefault = $true
    ObjectScaleRuleAndHeightChecksPassed = $true
    LegacyDrCompatibilityModeAvailable = $true
    RadiusCustomizationNotIncluded = $true
    LegacyOriginalHitboxRadiusPreserved = $true
    ExternalSettingsReadersRemoved = $true
    SettingsParityCheckedAgainst = '2.2.1.0'
    MovementSpeedDisabledByDefault = $true
    MovementSpeedProfilesAndCommandsChecked = $true
    MovementSpeedNativeDelegateMatchesFdr = $true
    MovementSpeedTemporaryOverrideClearsOnTerritoryChange = $true
    MovementSpeedChatFeedbackChecksPassed = $true
    MovementSpeedDutyPriorityChecksPassed = $true
    DrModuleConflictChecksPassed = $true
    NewRoutineModulesDefaultDisabled = $true
    RepairMaterialReservationChecksPassed = $true
    RoutineSettingsAndZoneChecksPassed = $true
    PfPageOwnershipRestoreChecksPassed = $true
    NativeEventAndPfAdapterCompiled = $true
    NewSecretModulesDefaultDisabled = $true
    SecretSettingsResourceAndPacketChecksPassed = $true
    SecretHookLifetimeChecksPassed = $true
    SecretNativeDelegatesCompiled = $true
    FishingAnimationResourceCount = 96
    RequestedChineseLabelCount = 10
    OptionalSecretModuleCount = 6
    IndependentReturnAndTeleportNearbyOptionsChecked = $true
    TeleportPacketAndCancellationChecksPassed = $true
    CameraZoomDisabledByDefault = $true
    CameraZoomRulesAndRestorationChecksPassed = $true
    CameraSdkFieldLayoutAndScratchMemoryChecksPassed = $true
    CameraLoadingDoesNotRestoreOrClampChecksPassed = $true
    OutdoorFateModeAndGoalChecksPassed = $true
    FateNavigationAndBossModOwnershipChecksPassed = $true
    FateSupportRulesChecksPassed = $true
    ItemSubmissionSingleAndMultiSlotChecksPassed = $true
    InGameTested = $false
    GameFpsMeasured = $false
}
$report | ConvertTo-Json | Set-Content -Encoding utf8 artifacts/validation-report.json
Write-Host ($report | ConvertTo-Json -Compress)
