param(
	[switch] $BuildOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoPath = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$solutionPath = Join-Path $repoPath 'MarkdownSpy.slnx'
$projectPath = Join-Path $repoPath 'src\MarkdownSpy\MarkdownSpy.csproj'

Push-Location -LiteralPath $repoPath
try
{
	dotnet build $solutionPath --configuration Debug --nologo
	if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

	if ($BuildOnly)
	{
		dotnet build $solutionPath --configuration Release --nologo
		exit $LASTEXITCODE
	}

	[xml] $properties = Get-Content -LiteralPath (Join-Path $repoPath 'src\Directory.Build.props') -Raw
	$version = $properties.SelectSingleNode('/Project/PropertyGroup/Version').InnerText.Trim()
	$artifacts = [IO.Directory]::CreateDirectory((Join-Path $repoPath 'artifacts'))
	$stage = $artifacts.CreateSubdirectory('.publish-' + [Guid]::NewGuid().ToString('N'))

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
		Move-Item -LiteralPath $stagedArchive -Destination $archive -Force
		Write-Host "Created $archive"
	}
	finally
	{
		$resolvedStage = Get-Item -LiteralPath $stage.FullName -Force
		if ($resolvedStage.Parent.FullName -ne $artifacts.FullName -or ($resolvedStage.Attributes -band [IO.FileAttributes]::ReparsePoint))
		{
			throw "Unexpected publish staging directory '$($resolvedStage.FullName)'."
		}

		Remove-Item -LiteralPath $resolvedStage.FullName -Recurse -Force
	}
}
finally
{
	Pop-Location
}
