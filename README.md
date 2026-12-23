[![Latest Release](https://img.shields.io/github/v/release/menees/MarkdownSpy)](https://github.com/menees/MarkdownSpy/releases)
[![Build](https://github.com/menees/MarkdownSpy/actions/workflows/build.yml/badge.svg)](https://github.com/menees/MarkdownSpy/actions/workflows/build.yml)

<img src="src/MarkdownSpy/Images/MarkdownSpy.svg" alt="Markdown Spy logo" width="128" height="128"/>

# Markdown Spy

Markdown Spy is a fast, portable, read-only Markdown viewer for Windows. It automatically reloads the open file when it changes and keeps your
scroll position.

## Run

Extract the portable ZIP, keep its files together, and run `MarkdownSpy.exe`. The x64 launcher requires the x64 Desktop Runtime and WebView2.
[.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) · [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)

Open a `.md` or `.markdown` file with **File > Open** (Ctrl+O), drag a file onto the window, or pass its path on the command line.
To associate Markdown files with Markdown Spy, use **Open with** in Explorer and select `MarkdownSpy.exe`. **File > Recent** keeps up to ten
files. Windows can also show recent files in the app's taskbar Jump List when the file type is associated with the app.

## Read and navigate

- Use **Find** (Ctrl+F) to search the rendered document. The toolbar's **Back** and **Forward** buttons (Alt+Left and Alt+Right) restore your
  place across heading jumps and linked Markdown files. Hover over a link to see where it leads. Web links open in your default browser.
- Toggle the **Table of Contents** from the toolbar or **View** menu. Drag the splitter to resize the pane and double-click it to reset the
  width. Put `[TOC]` on its own line with blank lines around it to add linked headings directly to the document.
- GitHub-style rendering supports tables, task lists, footnotes, alerts with icons, and emoji shortcodes. Supported language tags enable
  offline syntax highlighting in fenced code blocks. The viewer hides YAML front matter. Mermaid loads on demand and shows the source text
  if rendering is unavailable.
- In **View > Theme**, choose **System**, **Light**, or **Dark**. The app remembers the document theme and window placement.

## Edit and export

Use **File > Edit In** to open the source in an external editor. **View > Options** lets you set a preferred editor, choose whether to offer
Notepad++ and VS Code, reopen the previous document at startup, and remember whether the contents pane was visible. Windows Notepad is the
fallback when no configured editor is available.

Preferences and recent files are stored per Windows user. WebView2 keeps its browser data in `%LOCALAPPDATA%\MarkdownSpy`.

**File > Save as HTML** (Ctrl+Shift+S) exports a browser-ready document with its theme, formatting, linked headings, and rendered diagrams.
Supported local images are embedded and remote images stay linked. Fenced code blocks have a **Copy code** button in the viewer and in the
export. It copies plain text and briefly shows a checkmark. Copy works in saved HTML offline. Use the browser's print command to print the export.

## Build and release

Open [MarkdownSpy.slnx](MarkdownSpy.slnx) or run `Build.cmd` on Windows with the .NET 11 SDK to build Debug and Release.

To package a release, update `Version` in [src/Directory.Build.props](src/Directory.Build.props) and run the command for your shell.

- Command Prompt uses `Build.cmd -build $false -publish $true`.
- PowerShell uses `.\eng\build.ps1 -build $false -publish $true`.

The publish step writes the Release output to `artifacts/Core` and creates `artifacts/MarkdownSpy-Portable-<version>-Core.zip` beside it.
Attach the ZIP to the GitHub release. The Windows workflow runs both the build and publish steps on pushes and pull requests.

## Third-party notices

Markdown Spy source uses the [MIT license](LICENSE). [Markdig](https://github.com/xoofx/markdig) and the
[Menees libraries](https://github.com/menees/Libraries) supply Markdown parsing and Windows integration. Their license texts are in
[licenses/](licenses/), and the release ZIP also includes the WebView2 SDK license and notices.

The viewer loads [Mermaid](https://mermaid.js.org/) from jsDelivr when a document contains a Mermaid diagram.
The code copy buttons and Markdig's alerts use GitHub's Octicons. The release ZIP includes the [Octicons license](licenses/Octicons.txt).
Code highlighting uses [Highlight.js 11.12.0](https://github.com/highlightjs/highlight.js/tree/11.12.0) offline. The embedded archive contains
the upstream common browser bundle and PowerShell grammar. Its [license](licenses/Highlight.js.txt) is also included in the release ZIP.
