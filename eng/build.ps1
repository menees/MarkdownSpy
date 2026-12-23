param(
	[bool] $build = $true,
	[bool] $publish = $false
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoPath = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$solutionPath = Join-Path $repoPath 'MarkdownSpy.slnx'
$projectPath = Join-Path $repoPath 'src\MarkdownSpy\MarkdownSpy.csproj'
$publishLock = $null

Push-Location -LiteralPath $repoPath
try
{
	if ($build)
	{
		foreach ($configuration in @('Debug', 'Release'))
		{
			dotnet build $solutionPath --configuration $configuration --nologo
			if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
		}
	}

	if (!$publish) { return }

	[xml] $properties = Get-Content -LiteralPath (Join-Path $repoPath 'src\Directory.Build.props') -Raw
	$version = $properties.SelectSingleNode('/Project/PropertyGroup/Version').InnerText.Trim()
	$artifacts = [IO.Directory]::CreateDirectory((Join-Path $repoPath 'artifacts'))
	if ($artifacts.Attributes -band [IO.FileAttributes]::ReparsePoint)
	{
		throw "Unexpected artifacts directory '$($artifacts.FullName)'."
	}

	$publishLock = [IO.FileStream]::new((Join-Path $artifacts.FullName '.publish.lock'), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
		[IO.FileShare]::None, 1, [IO.FileOptions]::DeleteOnClose)
	$core = Join-Path $artifacts.FullName 'Core'
	$stage = $artifacts.CreateSubdirectory('.publish-' + [Guid]::NewGuid().ToString('N'))
	$previousCore = Join-Path $stage.FullName 'PreviousCore'
	$published = $false

	try
	{
		$publishPath = Join-Path $stage.FullName 'Core'
		dotnet publish $projectPath --configuration Release --output $publishPath -p:PublishProfile=Core --nologo
		if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

		Add-Type -AssemblyName System.IO.Compression.FileSystem
		$archiveName = "MarkdownSpy-Portable-$version-Core.zip"
		$stagedArchive = Join-Path $stage.FullName $archiveName
		$archive = Join-Path $artifacts.FullName $archiveName
		[IO.Compression.ZipFile]::CreateFromDirectory($publishPath, $stagedArchive)

		if (Test-Path -LiteralPath $core)
		{
			$previous = Get-Item -LiteralPath $core -Force
			if (!$previous.PSIsContainer -or ($previous.Attributes -band [IO.FileAttributes]::ReparsePoint))
			{
				throw "Unexpected publish directory '$core'."
			}

			[IO.Directory]::Move($core, $previousCore)
		}

		$installedCore = $false
		try
		{
			[IO.Directory]::Move($publishPath, $core)
			$installedCore = $true
			if ([IO.File]::Exists($archive))
			{
				[IO.File]::Replace($stagedArchive, $archive, "$stagedArchive.previous")
			}
			else
			{
				[IO.File]::Move($stagedArchive, $archive)
			}

			$published = $true
		}
		catch
		{
			if ($installedCore) { [IO.Directory]::Move($core, $publishPath) }
			if (Test-Path -LiteralPath $previousCore) { [IO.Directory]::Move($previousCore, $core) }
			throw
		}

		Write-Host "Published $core"
		Write-Host "Created $archive"
	}
	finally
	{
		$resolvedStage = Get-Item -LiteralPath $stage.FullName -Force
		if ($resolvedStage.Parent.FullName -ne $artifacts.FullName -or ($resolvedStage.Attributes -band [IO.FileAttributes]::ReparsePoint))
		{
			throw "Unexpected publish staging directory '$($resolvedStage.FullName)'."
		}

		if ($published -or !(Test-Path -LiteralPath $previousCore))
		{
			[IO.Directory]::Delete($resolvedStage.FullName, $true)
		}
	}
}
finally
{
	if ($null -ne $publishLock) { $publishLock.Dispose() }
	Pop-Location
}
