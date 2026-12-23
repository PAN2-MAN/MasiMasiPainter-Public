#!/bin/bash
# Run in the C# export step before xcodebuild. Arguments: plist and output object.
set -eu
plist="${1:?Info.plist}"
obj="${2:?object output}"
# Reserve stdout for the single xcodebuild argument read by ipad.mjs.
{
plutil -replace CFBundleDisplayName -string MMP "$plist"
plutil -replace UIFileSharingEnabled -bool YES "$plist"
plutil -replace LSSupportsOpeningDocumentsInPlace -bool YES "$plist"
plutil -replace UISupportedInterfaceOrientations -json '["UIInterfaceOrientationLandscapeLeft","UIInterfaceOrientationLandscapeRight"]' "$plist"
plutil -replace 'UISupportedInterfaceOrientations~ipad' -json '["UIInterfaceOrientationLandscapeLeft","UIInterfaceOrientationLandscapeRight"]' "$plist"
plutil -replace UIRequiresFullScreen -bool YES "$plist"
plutil -replace NSPhotoLibraryAddUsageDescription -string '描いた作品を写真に保存します。' "$plist"
plutil -lint "$plist"
xcrun --sdk iphoneos clang -arch arm64 -miphoneos-version-min=14.0 -fobjc-arc -fblocks -c "$(dirname "$0")/MMPPhotos.m" -o "$obj"
} >&2
printf '%s\n' "OTHER_LDFLAGS=\$(inherited) \"$obj\" -framework Photos -framework PhotosUI -framework UniformTypeIdentifiers -framework UIKit -Wl,-u,_MMPPickImageSource -Wl,-u,_MMPPickPhoto -Wl,-u,_MMPPhotoPickState -Wl,-u,_MMPPhotoPickCopy -Wl,-u,_MMPExportPNG -Wl,-u,_MMPPhotoState -Wl,-u,_MMPInstallRoll -Wl,-u,_MMPReadRoll -Wl,-export_dynamic"

