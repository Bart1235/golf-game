<#
.SYNOPSIS
Builds the camera-based swing detector for inclusion in a Unity Windows build.

.DESCRIPTION
Creates Assets/StreamingAssets/SwingDetector/SwingDetector.exe. Unity includes
StreamingAssets unchanged in the final game, so players do not need Python,
MediaPipe, or OpenCV installed separately.
#>

$ErrorActionPreference = 'Stop'

$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$detectorSource = Join-Path $projectRoot 'swing_detector.py'
$poseModel = Join-Path $projectRoot 'pose_landmarker.task'
$streamingAssets = Join-Path $projectRoot 'Assets\StreamingAssets'
$outputDirectory = Join-Path $streamingAssets 'SwingDetector'
$workDirectory = Join-Path $projectRoot 'Temp\SwingDetectorPyInstaller'

if (-not (Test-Path -LiteralPath $detectorSource)) {
    throw "Cannot find detector source: $detectorSource"
}

if (-not (Test-Path -LiteralPath $poseModel)) {
    throw "Cannot find pose model: $poseModel"
}

if (Test-Path -LiteralPath $outputDirectory) {
    Remove-Item -LiteralPath $outputDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $streamingAssets -Force | Out-Null

python -m PyInstaller `
    --noconfirm `
    --clean `
    --onedir `
    --console `
    --name SwingDetector `
    --distpath $streamingAssets `
    --workpath $workDirectory `
    --specpath $workDirectory `
    --add-data "$poseModel;." `
    --collect-all mediapipe `
    --collect-all cv2 `
    $detectorSource

$detectorExe = Join-Path $outputDirectory 'SwingDetector.exe'
if (-not (Test-Path -LiteralPath $detectorExe)) {
    throw "Packaging failed: $detectorExe was not created."
}

Write-Host "Swing detector packaged: $detectorExe"
