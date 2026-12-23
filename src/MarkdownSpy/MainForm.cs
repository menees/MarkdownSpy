namespace MarkdownSpy;

#region Using directives

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using Menees;
using Menees.Windows.Forms;

#endregion

internal sealed partial class MainForm : Form
{
	#region State

	private readonly string? startupPath;
	private Mutex? settingsMutex;
	private Icon? windowIcon;
	private ViewerOptions options = ViewerOptions.Default;
	private string theme = "System";
	private string? preferredEditor;
	private string? notepadPlusPlus;
	private string? vsCode;
	private bool editorsChecked;
	private MarkdownDocument? document;
	private CancellationTokenSource? documentLoad;
	private FileSystemWatcher? watcher;
	private string? documentHtml;
	private bool resetDocument;
	private bool fileLoaded;
	private bool openedFromRecent;
	private bool updateRecentOnLoad;
	private bool closing;
	private bool resourcesDisposed;

	#endregion

	#region Window lifecycle

	public MainForm() => this.InitializeComponent();

	internal MainForm(string? startupPath)
		: this()
	{
		this.startupPath = startupPath;
	}

	protected override void OnLoad(EventArgs e)
	{
		if (!this.DesignMode && this.settingsMutex is null)
		{
			this.settingsMutex = new Mutex(false, $@"Local\MarkdownSpy.Settings.{Environment.UserName}");
			using Stream iconResource = typeof(MainForm).Assembly.GetManifestResourceStream("MarkdownSpy.Images.MarkdownSpy.ico")!;
			this.windowIcon = new Icon(iconResource);
			this.Icon = this.windowIcon;
			// WebView2 hides this WinForms property. Native file drops use the base control.
			((Control)this.viewer).AllowDrop = true;
			this.LoadToolbarImages();
			this.formSaver.ContainerControl = this;
			this.WithSettingsLock(() =>
			{
				this.formSaver.Load();
				using ISettingsStore store = ApplicationInfo.CreateUserSettingsStore();
				this.ReloadRecent(store.RootNode);
				this.theme = store.RootNode.GetValue("Theme", "System");
				this.options = ViewerOptions.Load(store.RootNode);
				this.contentsMenu.Checked = this.options.RememberContents && store.RootNode.GetValue(ViewerOptions.ContentsSetting, false);
				this.contentsButton.Checked = this.contentsMenu.Checked;
				this.UpdateEditorMenus();
			});
		}

		base.OnLoad(e);
	}

	protected override async void OnShown(EventArgs e)
	{
		base.OnShown(e);
		if (this.settingsMutex is not null)
		{
			string? path = !string.IsNullOrWhiteSpace(this.startupPath) ? this.startupPath
				: this.options.ReloadPrevious ? this.recent.Items.FirstOrDefault() : null;
			if (path is not null)
			{
				this.OpenFile(path);
			}

			await Task.WhenAll(this.InitializeViewerAsync(), this.DetectEditorsAsync());
		}
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		this.closing = true;
		this.exportLifetime.Cancel();
		this.WithSettingsLock(this.formSaver.Save);
		base.OnFormClosed(e);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !this.resourcesDisposed)
		{
			this.resourcesDisposed = true;
			this.closing = true;
			this.exportLifetime.Cancel();
			this.exportLifetime.Dispose();
			this.watcher?.Dispose();
			this.documentLoad?.Cancel();
			this.documentLoad?.Dispose();
			foreach (ToolStripItem item in this.toolbar.Items)
			{
				item.Image?.Dispose();
			}

			this.components?.Dispose();
			this.settingsMutex?.Dispose();
			this.windowIcon?.Dispose();
		}

		base.Dispose(disposing);
	}

	#endregion

	#region Menu commands

	private void OnRecentMenuOpening(object? sender, EventArgs e) => this.WithSettingsLock(() =>
	{
		using ISettingsStore store = ApplicationInfo.CreateUserSettingsStore();
		this.ReloadRecent(store.RootNode);
	});

	private void OnRecentItemClick(object? sender, RecentItemClickEventArgs e) => this.OpenFile(e.Item, fromRecent: true);

	private void OnSavingLayout(object? sender, SettingsEventArgs e) => this.ReloadRecent(e.SettingsNode);

	private void OnEditInPreferred(object? sender, EventArgs e) => this.EditFile(this.preferredEditor);

	private void OnEditInNotepadPlusPlus(object? sender, EventArgs e) => this.EditFile(this.notepadPlusPlus);

	private void OnEditInVsCode(object? sender, EventArgs e) => this.EditFile(this.vsCode);

	private void OnEditInWindowsNotepad(object? sender, EventArgs e) => this.EditFile(Path.Combine(Environment.SystemDirectory, "notepad.exe"));

	private void OnExit(object? sender, EventArgs e) => this.Close();

	private void OnAbout(object? sender, EventArgs e) => WindowsUtility.ShowAboutBox(this, typeof(MainForm).Assembly);

	private void OnMenuDeactivate(object? sender, EventArgs e) => this.FocusViewer();

	private void OnThemeMenuOpening(object? sender, EventArgs e)
	{
		foreach (ToolStripMenuItem item in this.themeMenu.DropDownItems.OfType<ToolStripMenuItem>())
		{
			item.Checked = Equals(item.Tag, this.theme);
		}
	}

	private void OnThemeClick(object? sender, EventArgs e)
	{
		if (sender is ToolStripMenuItem { Tag: string name })
		{
			this.theme = name;
			this.UpdateViewerOptions();
			this.SavePreference("Theme", name);
		}
	}

	private void OnOpenFile(object? sender, EventArgs e)
	{
		using OpenFileDialog dialog = new()
		{
			Filter = "Markdown files (*.md;*.markdown)|*.md;*.markdown|All files (*.*)|*.*",
			RestoreDirectory = true,
			AddToRecent = false,
		};
		if (dialog.ShowDialog(this) == DialogResult.OK)
		{
			this.OpenFile(dialog.FileName);
		}
	}

	#endregion

	#region File loading and viewer focus

	private void OnFileDragEnter(object? sender, DragEventArgs e) => e.Effect = GetDroppedFile(e) is null ? DragDropEffects.None : DragDropEffects.Copy;

	private void OnFileDragDrop(object? sender, DragEventArgs e)
	{
		if (GetDroppedFile(e) is { } path)
		{
			this.OpenFile(path);
		}
	}

	private static string? GetDroppedFile(DragEventArgs e)
		=> e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files ? files[0] : null;

	private void OnReloadTimerTick(object? sender, EventArgs e)
	{
		this.debounceTimer.Stop();
		if (this.document is { } current)
		{
			this.StartRender(current);
		}
	}

	private void OnFocusTimerTick(object? sender, EventArgs e)
	{
		// WebView2Feedback #1895: the hidden Find window can remain foreground after it closes.
		if (!this.closing && WindowsShell.OwnsHiddenForegroundWindow(this.Handle))
		{
			this.Activate();
			this.FocusViewer();
		}
	}

	private void OnWindowActivated(object? sender, EventArgs e) => this.focusTimer.Stop();

	private void OnWindowDeactivated(object? sender, EventArgs e)
	{
		if (!this.closing && this.settingsMutex is not null)
		{
			this.focusTimer.Start();
		}
	}

	private void LoadDocument(MarkdownDocument next, bool fromRecent)
	{
		this.document = next;
		this.openedFromRecent = fromRecent;
		this.Text = $"{next.Title} - {Program.AppTitle}";
		this.documentHtml = null;
		this.resetDocument = true;
		this.updateRecentOnLoad = true;
		this.SetFileLoaded(false);
		this.WatchFile(next.Path);
		this.StartRender(next);
		this.ShowViewerDocument();
	}

	private void WatchFile(string path)
	{
		this.debounceTimer.Stop();
		this.watcher?.Dispose();
		this.watcher = null;
		try
		{
			this.watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
			{
				NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
				SynchronizingObject = this,
			};
			this.watcher.Changed += this.OnFileChanged;
			this.watcher.Created += this.OnFileChanged;
			this.watcher.Renamed += this.OnFileChanged;
			this.watcher.Error += (sender, _) => this.ScheduleRefresh(sender);
			this.watcher.EnableRaisingEvents = true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
		{
			this.watcher?.Dispose();
			this.watcher = null;
			Trace.TraceWarning(ex.Message);
		}
	}

	private void OnFileChanged(object sender, FileSystemEventArgs e) => this.ScheduleRefresh(sender);

	private void ScheduleRefresh(object sender)
	{
		if (!this.closing && ReferenceEquals(sender, this.watcher))
		{
			this.debounceTimer.Stop();
			this.debounceTimer.Start();
		}
	}

	private async void StartRender(MarkdownDocument current)
	{
		this.documentLoad?.Cancel();
		this.documentLoad?.Dispose();
		this.documentLoad = new CancellationTokenSource();
		CancellationToken token = this.documentLoad.Token;
		string? html = null;
		try
		{
			html = await Task.Run(() => current.RenderAsync(token), token);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException)
		{
			if (!token.IsCancellationRequested && !this.fileLoaded)
			{
				this.documentHtml = $"<p role=\"alert\">{WebUtility.HtmlEncode(ex.Message)}</p>";
				this.ShowViewerDocument();
			}

			if (!token.IsCancellationRequested && this.openedFromRecent && ex is FileNotFoundException or DirectoryNotFoundException)
			{
				this.openedFromRecent = false;
				this.ChangeRecent(current.Path, remove: true);
				WindowsUtility.ShowError(this, ex.Message);
			}
		}

		if (html is not null && !token.IsCancellationRequested)
		{
			this.documentHtml = html;
			this.ShowViewerDocument();
			if (!this.fileLoaded)
			{
				this.SetFileLoaded(true);
			}

			if (this.updateRecentOnLoad)
			{
				this.updateRecentOnLoad = false;
				this.ChangeRecent(current.Path, remove: false);
				WindowsShell.AddRecentDocument(current.Path);
			}

			this.openedFromRecent = false;
		}
	}

	private void SetFileLoaded(bool loaded)
	{
		this.fileLoaded = loaded;
		this.UpdateEditorMenus();
		this.UpdateHtmlExportState();
	}

	#endregion

	#region Editors and options

	private async Task DetectEditorsAsync()
	{
		ViewerOptions current = this.options;
		this.preferredEditor = null;
		this.notepadPlusPlus = null;
		this.vsCode = null;
		this.editorsChecked = false;
		this.UpdateEditorMenus();
		(string? preferred, string? notepad, string? code) = await Task.Run(() => (
			File.Exists(current.PreferredEditor) ? current.PreferredEditor : null,
			current.UseNotepadPlusPlus ? WindowsShell.FindEditor(useVsCode: false) : null,
			current.UseVsCode ? WindowsShell.FindEditor(useVsCode: true) : null));
		if (!this.closing && ReferenceEquals(current, this.options))
		{
			this.preferredEditor = preferred;
			this.notepadPlusPlus = notepad;
			this.vsCode = code;
			this.editorsChecked = true;
			this.UpdateEditorMenus();
		}
	}

	private void UpdateEditorMenus()
	{
		bool useWindowsNotepad = this.editorsChecked && this.preferredEditor is null && this.notepadPlusPlus is null && this.vsCode is null;
		this.editInPreferred.Available = this.options.PreferredEditor.Length > 0;
		string preferredName = Path.GetFileNameWithoutExtension(this.options.PreferredEditor);
		string caption = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(preferredName).Replace("&", "&&", StringComparison.Ordinal);
		this.editInPreferred.Text = $"Edit In {caption}";
		this.editInPreferred.Enabled = this.fileLoaded && this.preferredEditor is not null;
		this.editInNotepadPlusPlus.Available = this.options.UseNotepadPlusPlus && !useWindowsNotepad;
		this.editInVsCode.Available = this.options.UseVsCode && !useWindowsNotepad;
		this.editInWindowsNotepad.Available = useWindowsNotepad;
		this.editInNotepadPlusPlus.Enabled = this.fileLoaded && this.notepadPlusPlus is not null;
		this.editInVsCode.Enabled = this.fileLoaded && this.vsCode is not null;
		this.editInWindowsNotepad.Enabled = this.fileLoaded && this.editInWindowsNotepad.Available;
	}

	private async void ShowOptions(object? sender, EventArgs e)
	{
		using OptionsDialog dialog = new(this.options);
		if (dialog.ShowDialog(this) == DialogResult.OK)
		{
			await this.ApplyOptionsAsync(dialog.Options);
		}
	}

	private async Task ApplyOptionsAsync(ViewerOptions options)
	{
		bool detectEditors = this.options.PreferredEditor != options.PreferredEditor || this.options.UseNotepadPlusPlus != options.UseNotepadPlusPlus
			|| this.options.UseVsCode != options.UseVsCode;
		this.options = options;
		this.WithSettingsLock(() =>
		{
			using ISettingsStore store = ApplicationInfo.CreateUserSettingsStore();
			options.Save(store.RootNode);
			if (options.RememberContents)
			{
				store.RootNode.SetValue(ViewerOptions.ContentsSetting, this.contentsMenu.Checked);
			}
			else
			{
				store.RootNode.DeleteSetting(ViewerOptions.ContentsSetting);
			}

			store.Save();
		});
		if (detectEditors || !this.editorsChecked)
		{
			await this.DetectEditorsAsync();
		}
	}

	private void EditFile(string? executable)
	{
		if (executable is not null && this.fileLoaded && this.document is { } current)
		{
			try
			{
				WindowsShell.OpenEditor(executable, current.Path);
			}
			catch (Win32Exception ex)
			{
				WindowsUtility.ShowError(this, ex.Message);
			}
		}
	}

	#endregion

	#region User settings

	private void ChangeRecent(string path, bool remove) => this.WithSettingsLock(() =>
	{
		using ISettingsStore store = ApplicationInfo.CreateUserSettingsStore();
		this.ReloadRecent(store.RootNode);
		if (remove)
		{
			this.recent.Remove(path);
		}
		else
		{
			this.recent.Add(path);
		}

		this.recent.Save(store.RootNode);
		store.Save();
	});

	private void ReloadRecent(ISettingsNode settings)
	{
		this.recent.Clear();
		this.recent.Load(settings);
	}

	private void SavePreference<T>(string key, T value) => this.WithSettingsLock(() =>
	{
		using ISettingsStore store = ApplicationInfo.CreateUserSettingsStore();
		store.RootNode.SetValue(key, value?.ToString());
		store.Save();
	});

	private void WithSettingsLock(Action action)
	{
		if (this.settingsMutex is { } mutex)
		{
			bool acquired;
			try
			{
				acquired = mutex.WaitOne(TimeSpan.FromSeconds(1));
			}
			catch (AbandonedMutexException)
			{
				// The previous owner exited, and this process now owns the mutex.
				acquired = true;
			}

			if (acquired)
			{
				try
				{
					action();
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
				{
					Trace.TraceWarning(ex.Message);
				}
				finally
				{
					mutex.ReleaseMutex();
				}
			}
			else
			{
				Trace.TraceWarning("Timed out waiting for Markdown Spy settings.");
			}
		}
	}

	#endregion
}
