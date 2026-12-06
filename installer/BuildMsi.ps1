$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot '../src/ZoppaPaths/ZoppaPaths.csproj'
dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'zpaths build failed.' }

$projectDirectory = Split-Path (Resolve-Path -LiteralPath $project).Path
$application = Join-Path $projectDirectory 'bin/Release'
$release = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'Release') -Force
$work = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('zpaths-msi-' + [Guid]::NewGuid()))
try {
    # Keep product metadata in sync with the Visual Studio Setup Project.
    $setup = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ZoppaPathsInstaller.vdproj') -Raw
    function Get-ProductSetting([string] $Name) {
        $match = [regex]::Match($setup, ('(?m)^        "{0}" = "8:([^"]+)"' -f $Name))
        if (!$match.Success) { throw "Missing setup property: $Name" }
        $match.Groups[1].Value
    }

    $files = @(
        @{ Key = 'ZpathsExe'; Name = 'zpaths.exe'; MsiName = 'zpaths.exe'; Directory = 'INSTALLDIR'; ComponentId = '{9C191F18-6763-47D6-89B3-854CEC627942}' }
        @{ Key = 'ZpathsConfig'; Name = 'zpaths.exe.config'; MsiName = 'ZPATHS~1.CON|zpaths.exe.config'; Directory = 'INSTALLDIR'; ComponentId = '{07AFF054-5E29-4F9B-B8F8-FB33515931F3}' }
        @{ Key = 'ZpathsJapanese'; Name = 'ja/zpaths.resources.dll'; MsiName = 'ZPATHS~1.DLL|zpaths.resources.dll'; Directory = 'JapaneseResources'; ComponentId = '{0E6866BA-D172-46F0-97D1-61F43B88833D}' }
    )
    $directive = @(
        '.Set CabinetNameTemplate=payload.cab'
        '.Set Cabinet=ON'
        '.Set Compress=ON'
        '.Set CompressionType=MSZIP'
        '.Set DiskDirectoryTemplate=.'
    )
    foreach ($file in $files) {
        $source = Get-Item -LiteralPath (Join-Path $application $file.Name)
        $file.Size = $source.Length
        $file.Version = $source.VersionInfo.FileVersion
        $directive += '"{0}" {1}' -f $source.FullName, $file.Key
    }

    Push-Location $work.FullName
    try {
        Set-Content -LiteralPath payload.ddf -Value $directive -Encoding ASCII
        & makecab.exe /F payload.ddf | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Cabinet build failed.' }
    }
    finally { Pop-Location }

    $installer = New-Object -ComObject WindowsInstaller.Installer
    $output = Join-Path $work.FullName 'zpaths_installer.msi'
    $database = $installer.OpenDatabase($output, 3)

    function Invoke-MsiSql([string] $Sql, $Record = $null) {
        try { $view = $database.OpenView($Sql) }
        catch { throw "MSI SQL rejected: $Sql. $_" }
        try {
            if ($null -eq $Record) { $null = $view.Execute() }
            else { $null = $view.Execute($Record) }
        }
        finally {
            $null = $view.Close()
            $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
        }
    }

    Invoke-MsiSql 'CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) LOCALIZABLE PRIMARY KEY `Property`)'
    Invoke-MsiSql 'CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)'
    Invoke-MsiSql 'CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)'
    Invoke-MsiSql 'CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)'
    Invoke-MsiSql 'CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)'
    Invoke-MsiSql 'CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)'
    Invoke-MsiSql 'CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)'
    Invoke-MsiSql 'CREATE TABLE `Environment` (`Environment` CHAR(72) NOT NULL, `Name` CHAR(255) NOT NULL LOCALIZABLE, `Value` CHAR(255) LOCALIZABLE, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Environment`)'
    Invoke-MsiSql 'CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)'
    Invoke-MsiSql 'CREATE TABLE `AdminExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)'
    # AppSearch requires this table even when RegLocator reads a raw registry value.
    Invoke-MsiSql 'CREATE TABLE `Signature` (`Signature` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `MinVersion` CHAR(20), `MaxVersion` CHAR(20), `MinSize` LONG, `MaxSize` LONG, `MinDate` LONG, `MaxDate` LONG, `Languages` CHAR(255) PRIMARY KEY `Signature`)'
    Invoke-MsiSql 'CREATE TABLE `AppSearch` (`Property` CHAR(72) NOT NULL, `Signature_` CHAR(72) NOT NULL PRIMARY KEY `Property`, `Signature_`)'
    Invoke-MsiSql 'CREATE TABLE `RegLocator` (`Signature_` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL, `Name` CHAR(255), `Type` SHORT PRIMARY KEY `Signature_`)'
    Invoke-MsiSql 'CREATE TABLE `LaunchCondition` (`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Condition`)'
    Invoke-MsiSql 'CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`)'

    $properties = @{
        ProductName = Get-ProductSetting 'ProductName'
        ProductCode = Get-ProductSetting 'ProductCode'
        ProductVersion = Get-ProductSetting 'ProductVersion'
        UpgradeCode = Get-ProductSetting 'UpgradeCode'
        Manufacturer = Get-ProductSetting 'Manufacturer'
        ProductLanguage = '1033'
        SecureCustomProperties = 'ZPATHS_OLDER_PRODUCTS;ZPATHS_NEWER_PRODUCTS'
    }
    foreach ($property in $properties.GetEnumerator()) {
        Invoke-MsiSql ('INSERT INTO `Property` (`Property`, `Value`) VALUES (''{0}'', ''{1}'')' -f $property.Key, $property.Value)
    }

    Invoke-MsiSql ('INSERT INTO `Upgrade` (`UpgradeCode`, `VersionMax`, `Attributes`, `ActionProperty`) VALUES (''{0}'', ''{1}'', 0, ''ZPATHS_OLDER_PRODUCTS'')' -f $properties.UpgradeCode, $properties.ProductVersion)
    # OnlyDetect (2) detects strictly newer versions without removing them.
    Invoke-MsiSql ('INSERT INTO `Upgrade` (`UpgradeCode`, `VersionMin`, `Attributes`, `ActionProperty`) VALUES (''{0}'', ''{1}'', 2, ''ZPATHS_NEWER_PRODUCTS'')' -f $properties.UpgradeCode, $properties.ProductVersion)

    Invoke-MsiSql 'INSERT INTO `Directory` (`Directory`, `DefaultDir`) VALUES (''TARGETDIR'', ''SourceDir'')'
    Invoke-MsiSql 'INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES (''LocalAppDataFolder'', ''TARGETDIR'', ''.'')'
    Invoke-MsiSql 'INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES (''ManufacturerDir'', ''LocalAppDataFolder'', ''ZOPPA_~1|zoppa_software'')'
    Invoke-MsiSql 'INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES (''INSTALLDIR'', ''ManufacturerDir'', ''ZOPPAP~1|ZoppaPaths'')'
    Invoke-MsiSql 'INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES (''JapaneseResources'', ''INSTALLDIR'', ''ja'')'
    Invoke-MsiSql 'INSERT INTO `Feature` (`Feature`, `Title`, `Display`, `Level`, `Directory_`, `Attributes`) VALUES (''Main'', ''zpaths'', 1, 1, ''INSTALLDIR'', 0)'
    for ($i = 0; $i -lt $files.Count; $i++) {
        $file = $files[$i]
        Invoke-MsiSql ('INSERT INTO `Component` (`Component`, `ComponentId`, `Directory_`, `Attributes`, `KeyPath`) VALUES (''{0}'', ''{1}'', ''{2}'', 0, ''{0}'')' -f $file.Key, $file.ComponentId, $file.Directory)
        Invoke-MsiSql ('INSERT INTO `FeatureComponents` (`Feature_`, `Component_`) VALUES (''Main'', ''{0}'')' -f $file.Key)
        $version = if ($file.Version) { "'$($file.Version)'" } else { "''" }
        Invoke-MsiSql ('INSERT INTO `File` (`File`, `Component_`, `FileName`, `FileSize`, `Version`, `Attributes`, `Sequence`) VALUES (''{0}'', ''{0}'', ''{1}'', {2}, {3}, 512, {4})' -f $file.Key, $file.MsiName, $file.Size, $version, ($i + 1))
    }

    Invoke-MsiSql ('INSERT INTO `Media` (`DiskId`, `LastSequence`, `Cabinet`) VALUES (1, {0}, ''#payload.cab'')' -f $files.Count)
    $cabinet = $installer.CreateRecord(2)
    $cabinet.StringData(1) = 'payload.cab'
    $cabinet.SetStream(2, (Join-Path $work.FullName 'payload.cab'))
    Invoke-MsiSql 'INSERT INTO `_Streams` (`Name`, `Data`) VALUES (?, ?)' $cabinet

    Invoke-MsiSql 'INSERT INTO `AppSearch` (`Property`, `Signature_`) VALUES (''NETFRAMEWORKRELEASE'', ''NetFrameworkRelease'')'
    Invoke-MsiSql 'INSERT INTO `RegLocator` (`Signature_`, `Root`, `Key`, `Name`, `Type`) VALUES (''NetFrameworkRelease'', 2, ''SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'', ''Release'', 2)'
    Invoke-MsiSql 'INSERT INTO `LaunchCondition` (`Condition`, `Description`) VALUES (''Installed OR NETFRAMEWORKRELEASE >= "#528040"'', ''zpaths requires .NET Framework 4.8 or later.'')'
    Invoke-MsiSql 'INSERT INTO `LaunchCondition` (`Condition`, `Description`) VALUES (''Installed OR NOT ZPATHS_NEWER_PRODUCTS'', ''A newer version of zpaths is already installed.'')'

    $actions = [ordered]@{
        FindRelatedProducts = 25; AppSearch = 100; LaunchConditions = 400; CostInitialize = 800; FileCost = 900
        CostFinalize = 1000; InstallValidate = 1400; InstallInitialize = 1500
        RemoveExistingProducts = 1550; ProcessComponents = 1600; UnpublishFeatures = 1800; RemoveEnvironmentStrings = 3300
        RemoveFiles = 3500; InstallFiles = 4000; WriteEnvironmentStrings = 5200
        RegisterUser = 6000; RegisterProduct = 6100; PublishFeatures = 6300
        PublishProduct = 6400; InstallFinalize = 6600
    }
    foreach ($action in $actions.GetEnumerator()) {
        Invoke-MsiSql ('INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES (''{0}'', {1})' -f $action.Key, $action.Value)
    }
    foreach ($action in 'CostInitialize', 'FileCost', 'CostFinalize', 'InstallValidate', 'InstallInitialize', 'InstallFiles', 'InstallFinalize') {
        Invoke-MsiSql ('INSERT INTO `AdminExecuteSequence` (`Action`, `Sequence`) VALUES (''{0}'', {1})' -f $action, $actions[$action])
    }
    Invoke-MsiSql 'INSERT INTO `AdminExecuteSequence` (`Action`, `Sequence`) VALUES (''InstallAdminPackage'', 3900)'

    Invoke-MsiSql 'INSERT INTO `Environment` (`Environment`, `Name`, `Value`, `Component_`) VALUES (''ZoppaPathsUserPath'', ''=-Path'', ''[~];[INSTALLDIR]'', ''ZpathsExe'')'

    $summary = $database.SummaryInformation(8)
    $summary.Property(2) = 'Installation Database'
    $summary.Property(3) = $properties.ProductName
    $summary.Property(4) = $properties.Manufacturer
    $summary.Property(7) = 'Intel;1033'
    $summary.Property(9) = '{' + [Guid]::NewGuid().ToString().ToUpperInvariant() + '}'
    $summary.Property(14) = 200
    $summary.Property(15) = 10
    $summary.Persist()
    $database.Commit()
    $null = [Runtime.InteropServices.Marshal]::ReleaseComObject($summary)
    $null = [Runtime.InteropServices.Marshal]::ReleaseComObject($database)

    $database = $null
    $bootstrapperPath = Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Microsoft SDKs/ClickOnce Bootstrapper'
    $bootstrapperProjectPath = Join-Path $work.FullName 'Bootstrapper.proj'
    $bootstrapperProject = @(
        '<Project>'
        '  <ItemGroup><BootstrapperFile Include=".NETFramework,Version=v4.8"><Install>true</Install></BootstrapperFile></ItemGroup>'
        '  <Target Name="Build">'
        '    <GenerateBootstrapper ApplicationFile="zpaths_installer.msi" ApplicationName="zpaths"'
        '        BootstrapperItems="@(BootstrapperFile)" ComponentsLocation="HomeSite" Culture="ja-JP"'
        '        FallbackCulture="en-US" Path="$(BootstrapperPath)" OutputPath="$(MSBuildProjectDirectory)" />'
        '  </Target>'
        '</Project>'
    )
    Set-Content -LiteralPath $bootstrapperProjectPath -Value $bootstrapperProject -Encoding UTF8
    $vswhere = Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Microsoft Visual Studio/Installer/vswhere.exe'
    $msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe'
    if (!$msbuild) { throw 'Visual Studio MSBuild was not found.' }
    & $msbuild $bootstrapperProjectPath "-p:BootstrapperPath=$bootstrapperPath" -verbosity:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Bootstrapper build failed.' }

    Copy-Item -LiteralPath $output, (Join-Path $work.FullName 'setup.exe') -Destination $release.FullName -Force
}
finally {
    if ($null -ne $database -and [Runtime.InteropServices.Marshal]::IsComObject($database)) {
        try { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) } catch [Runtime.InteropServices.InvalidComObjectException] {}
    }
    Get-ChildItem -LiteralPath $work.FullName -File | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName -ErrorAction SilentlyContinue
    }
    if (!(Get-ChildItem -LiteralPath $work.FullName -Force)) {
        [IO.Directory]::Delete($work.FullName)
    }
}
