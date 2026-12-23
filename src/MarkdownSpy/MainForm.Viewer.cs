namespace MarkdownSpy;

#region Using directives

using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Menees.Windows.Forms;
using Microsoft.Web.WebView2.Core;

#endregion

internal sealed partial class MainForm
{
	#region Initialization

	private const string HighlightScriptUrl = "https://markdownspy.example/highlight.js";
	private const int NonceByteCount = 24;

	private string? viewerPage;
	private string? mappedRoot;
	private ulong? viewerNavigationId;
	private bool viewerLoading;
	private bool viewerReady;

	private async Task InitializeViewerAsync()
	{
		try
		{
			using Stream htmlResource = typeof(MainForm).Assembly.GetManifestResourceStream("MarkdownSpy.DocumentView.html")!;
			using StreamReader reader = new(htmlResource);
			this.viewerPage = reader.ReadToEnd()
				.Replace("{{NONCE}}", Convert.ToHexString(RandomNumberGenerator.GetBytes(NonceByteCount)), StringComparison.Ordinal)
				.Replace("{{HIGHLIGHT_SCRIPT_URL}}", HighlightScriptUrl, StringComparison.Ordinal);

			string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownSpy");
			CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataFolder);
			if (!this.closing)
			{
				await this.viewer.EnsureCoreWebView2Async(environment);
				if (!this.closing)
				{
					this.ConfigureViewer(environment);
				}
			}
		}
		catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or ArgumentException)
		{
			if (!this.closing)
			{
				this.ShowViewerError(ex.Message);
			}
		}
	}

	private void ConfigureViewer(CoreWebView2Environment environment)
	{
		CoreWebView2 core = this.viewer.CoreWebView2;
		core.Settings.IsStatusBarEnabled = false;
		core.Settings.AreDevToolsEnabled = false;
		core.Settings.AreHostObjectsAllowed = false;
		core.AddWebResourceRequestedFilter(HighlightScriptUrl, CoreWebView2WebResourceContext.Script, CoreWebView2WebResourceRequestSourceKinds.Document);
		core.WebResourceRequested += (_, e) =>
		{
			if (e.Request.Uri == HighlightScriptUrl)
			{
				using Stream resource = typeof(MainForm).Assembly.GetManifestResourceStream("MarkdownSpy.ThirdParty.Highlight.js.gz")!;
				using GZipStream compressed = new(resource, CompressionMode.Decompress);
				MemoryStream script = new();
				compressed.CopyTo(script);
				script.Position = 0;
				e.Response = environment.CreateWebResourceResponse(script, (int)HttpStatusCode.OK, "OK", "Content-Type: text/javascript; charset=utf-8");
			}
		};
		core.NavigationStarting += this.OnNavigationStarting;
		core.NavigationCompleted += this.OnNavigationCompleted;
		core.FrameNavigationStarting += (_, e) => e.Cancel = true;
		core.NewWindowRequested += (_, e) =>
		{
			e.Handled = true;
			if (e.IsUserInitiated)
			{
				this.QueueLink(e.Uri);
			}
		};
		core.LaunchingExternalUriScheme += (_, e) =>
		{
			e.Cancel = true;
			if (e.IsUserInitiated && e.Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
			{
				this.QueueLink(e.Uri);
			}
		};
		core.DownloadStarting += (_, e) => e.Cancel = true;
		core.SaveAsUIShowing += (_, e) => e.Cancel = true;
		core.WebMessageReceived += this.OnWebMessageReceived;
		this.viewer.KeyDown += (_, e) =>
		{
			if (this.HandleHistoryKey(e.KeyData) || this.menus.ForwardKey(e.KeyData))
			{
				e.SuppressKeyPress = true;
			}
		};
		this.ShowViewerDocument();
	}

	private void ShowViewerError(string message)
	{
		this.viewer.Hide();
		this.Controls.Add(new TextBox
		{
			Dock = DockStyle.Fill,
			Multiline = true,
			ReadOnly = true,
			Text = $"Unable to load the Markdown viewer.{Environment.NewLine}{Environment.NewLine}{message}",
		});
		this.commandBar.BringToFront();
	}

	#endregion

	#region Document navigation and messages

	private void ShowViewerDocument()
	{
		if (this.viewer.CoreWebView2 is { } core && !this.viewerLoading && !this.closing)
		{
			string? root = this.document?.Root;
			if (!this.viewerReady || !string.Equals(this.mappedRoot, root, StringComparison.OrdinalIgnoreCase))
			{
				if (root is not null)
				{
					core.SetVirtualHostNameToFolderMapping(MarkdownDocument.VirtualHost, root, CoreWebView2HostResourceAccessKind.DenyCors);
				}

				this.mappedRoot = root;
				this.viewerReady = false;
				this.viewerLoading = true;
				core.NavigateToString(this.viewerPage!);
			}
			else if (this.documentHtml is { } html && this.document is { } current)
			{
				this.PostViewerMessage(new
				{
					baseUrl = current.BaseUrl,
					localRoot = new Uri(current.Root).AbsoluteUri,
					localFile = new Uri(current.Path).AbsoluteUri,
					title = current.Title,
					html,
					reset = this.resetDocument,
					location = this.locationPending ? this.GetViewerLocation() : null,
				});
				this.resetDocument = false;
				this.locationPending = false;
			}
		}
	}

	private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
	{
		bool viewerUri = e.Uri == "about:blank" || e.Uri.StartsWith("data:text/html;", StringComparison.Ordinal);
		if (this.viewerLoading && this.viewerNavigationId is null && viewerUri && !e.IsUserInitiated && !e.IsRedirected)
		{
			this.viewerNavigationId = e.NavigationId;
		}
		else
		{
			e.Cancel = true;
			if (e.IsUserInitiated)
			{
				this.QueueLink(e.Uri);
			}
		}
	}

	private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
	{
		if (this.viewerNavigationId == e.NavigationId)
		{
			this.viewerNavigationId = null;
			this.viewerLoading = false;
			if (e.IsSuccess)
			{
				this.viewerReady = true;
				this.findMenu.Enabled = true;
				this.UpdateViewerOptions();
				this.ShowViewerDocument();
				this.UpdateHtmlExportState();
				this.FocusViewer();
			}
			else
			{
				this.ShowViewerError(e.WebErrorStatus.ToString());
			}
		}
	}

	private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		if (!this.closing && this.viewerReady && (e.Source == "about:blank" || e.Source == this.viewer.CoreWebView2.Source))
		{
			using JsonDocument message = JsonDocument.Parse(e.WebMessageAsJson);
			JsonElement data = message.RootElement;
			if (data.ValueKind == JsonValueKind.Object
				&& data.TryGetProperty("viewId", out JsonElement id) && id.ValueKind == JsonValueKind.Number
				&& id.TryGetInt32(out int sourceViewId) && sourceViewId == this.viewId)
			{
				if (data.TryGetProperty("target", out JsonElement target) && target.ValueKind == JsonValueKind.String)
				{
					this.QueueLink(target.GetString()!);
				}
				else if (data.TryGetProperty("copyId", out JsonElement request) && request.ValueKind == JsonValueKind.Number
					&& request.TryGetInt32(out int copyId) && data.TryGetProperty("text", out JsonElement text)
					&& text.ValueKind == JsonValueKind.String && text.GetString() is { Length: > 0 } code)
				{
					this.CopyCode(copyId, code);
				}
			}
		}
	}

	private void CopyCode(int copyId, string code)
	{
		bool copied;
		try
		{
			Clipboard.SetText(code, TextDataFormat.UnicodeText);
			copied = true;
		}
		catch (ExternalException)
		{
			copied = false;
		}

		this.PostViewerMessage(new { copyId, copied });
	}

	private void QueueLink(string target)
	{
		if (!this.closing && this.viewerReady && !this.locationPending)
		{
			int sourceViewId = this.viewId;
			this.BeginInvoke(() =>
			{
				if (!this.closing && this.viewId == sourceViewId)
				{
					if (target.StartsWith('#'))
					{
						this.FollowAnchor(target[1..], sourceViewId);
					}
					else if (Uri.TryCreate(target, UriKind.Absolute, out Uri? uri))
					{
						this.OpenLink(uri, this.mappedRoot);
					}
				}
			});
		}
	}

	private void OpenLink(Uri uri, string? root)
	{
		if (!this.closing)
		{
			try
			{
				if (MarkdownDocument.ResolveLink(uri, root) is { } path)
				{
					if (MarkdownDocument.IsMarkdownPath(path))
					{
						this.OpenFile(path, uri.Fragment.Length > 1 ? uri.Fragment[1..] : string.Empty);
					}
					else if (WindowsShell.CanOpenLocalLink(path))
					{
						WindowsUtility.ShellExecute(this, path);
					}
				}
				else if (!uri.Host.Equals(MarkdownDocument.VirtualHost, StringComparison.OrdinalIgnoreCase)
					&& uri.Scheme is "http" or "https" or "mailto")
				{
					WindowsShell.OpenLink(uri);
				}
			}
			catch (Exception ex) when (ex is Win32Exception or IOException or ArgumentException or NotSupportedException)
			{
				WindowsUtility.ShowError(this, ex.Message);
			}
		}
	}

	#endregion

	#region Viewer commands

	private void UpdateViewerOptions()
	{
		if (this.viewerReady)
		{
			this.PostViewerMessage(new { this.theme, contents = this.contentsMenu.Checked });
		}
	}

	private void PostViewerMessage<T>(T message) => this.viewer.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));

	private void FocusViewer()
	{
		if (!this.closing)
		{
			this.viewer.Focus();
		}
	}

	private async void OnFind(object? sender, EventArgs e)
	{
		await Task.Yield();
		if (this.viewerReady && !this.closing)
		{
			CoreWebView2 core = this.viewer.CoreWebView2;
			CoreWebView2FindOptions options = core.Environment.CreateFindOptions();
			options.FindTerm = string.Empty;
			await core.Find.StartAsync(options);
		}
	}

	#endregion
}
