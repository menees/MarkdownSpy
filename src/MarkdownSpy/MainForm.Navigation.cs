namespace MarkdownSpy;

#region Using directives

using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Menees.Windows.Forms;

#endregion

internal sealed partial class MainForm
{
	#region Navigation history

	private readonly List<HistoryEntry> history = [];
	private Task navigationQueue = Task.CompletedTask;
	private int historyIndex = -1;
	private int viewId;
	private bool locationPending;

	private HistoryEntry? CurrentHistoryEntry => this.historyIndex < 0 ? null : this.history[this.historyIndex];

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		=> this.HandleHistoryKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

	private void OpenFile(string path, string? fragment = null, bool fromRecent = false)
	{
		this.QueueNavigation(async () =>
		{
			MarkdownDocument next = MarkdownDocument.FromPath(path);
			if (this.IsCurrentDocument(next) && fragment is null)
			{
				this.openedFromRecent = fromRecent;
				this.updateRecentOnLoad = true;
				this.StartRender(this.document!);
			}
			else
			{
				await this.NavigateToAsync(next, fragment, fromRecent);
			}
		});
	}

	private void FollowAnchor(string fragment, int sourceViewId)
	{
		this.QueueNavigation(async () =>
		{
			if (sourceViewId == this.viewId && this.document is { } current)
			{
				await this.NavigateToAsync(current, fragment, fromRecent: false);
			}
		});
	}

	private async Task NavigateToAsync(MarkdownDocument next, string? fragment, bool fromRecent)
	{
		HistoryEntry? current = this.CurrentHistoryEntry;
		if (current is not null && this.IsCurrentDocument(next) && (current.Fragment ?? string.Empty) == (fragment ?? string.Empty))
		{
			current.Position = null;
		}
		else
		{
			await this.CaptureScrollPositionAsync();
			if (this.closing)
			{
				return;
			}

			int insertAt = ++this.historyIndex;
			this.history.RemoveRange(insertAt, this.history.Count - insertAt);
			this.history.Add(new HistoryEntry(next, fragment));
		}

		this.ShowHistoryEntry(fromRecent);
	}

	private bool CanMoveHistory(int offset)
	{
		int index = this.historyIndex + offset;
		return index >= 0 && index < this.history.Count;
	}

	private void MoveHistory(int offset)
	{
		this.QueueNavigation(async () =>
		{
			if (this.CanMoveHistory(offset))
			{
				await this.CaptureScrollPositionAsync();
				if (!this.closing)
				{
					this.historyIndex += offset;
					this.ShowHistoryEntry(fromRecent: false);
					this.FocusViewer();
				}
			}
		});
	}

	private void ShowHistoryEntry(bool fromRecent)
	{
		HistoryEntry entry = this.CurrentHistoryEntry!;
		this.viewId++;
		this.locationPending = true;
		this.backButton.Enabled = this.CanMoveHistory(-1);
		this.forwardButton.Enabled = this.CanMoveHistory(1);
		if (!this.IsCurrentDocument(entry.Document))
		{
			this.LoadDocument(entry.Document, fromRecent);
		}
		else if (this.viewerReady && this.documentHtml is not null)
		{
			this.PostViewerMessage(new { location = this.GetViewerLocation() });
			this.locationPending = false;
		}
	}

	private object GetViewerLocation()
	{
		HistoryEntry entry = this.CurrentHistoryEntry!;
		return new
		{
			this.viewId,
			fragment = entry.Fragment,
			position = entry.Position is { } position ? new { x = position.X, y = position.Y } : null,
		};
	}

	private async Task CaptureScrollPositionAsync()
	{
		if (!this.viewerReady || this.locationPending || this.CurrentHistoryEntry is not { } entry)
		{
			return;
		}

		try
		{
			const string ReadPosition = "[Number(document.documentElement.dataset.viewId), window.scrollX, window.scrollY]";
			string json = await this.viewer.ExecuteScriptAsync(ReadPosition);
			using JsonDocument position = JsonDocument.Parse(json);
			JsonElement values = position.RootElement;
			if (!this.closing && values.ValueKind == JsonValueKind.Array && values[0].ValueKind == JsonValueKind.Number
				&& values[0].GetInt32() == this.viewId)
			{
				entry.Position = (values[1].GetDouble(), values[2].GetDouble());
			}
		}
		catch (Exception ex) when (ex is InvalidOperationException or COMException)
		{
			// The viewer can become unavailable while a window is closing or its browser process exits.
		}
	}

	private bool IsCurrentDocument(MarkdownDocument next) => string.Equals(next.Path, this.document?.Path, StringComparison.OrdinalIgnoreCase);

	private bool HandleHistoryKey(Keys keyData)
	{
		int offset = keyData switch
		{
			Keys.Alt | Keys.Left => -1,
			Keys.Alt | Keys.Right => 1,
			_ => 0,
		};
		if (offset != 0)
		{
			this.BeginInvoke(() => this.MoveHistory(offset));
		}

		return offset != 0;
	}

	#endregion

	#region Navigation queue

	private void QueueNavigation(Func<Task> action) => this.navigationQueue = this.NavigateAfterAsync(this.navigationQueue, action);

	private async Task NavigateAfterAsync(Task previous, Func<Task> action)
	{
		await previous;
		if (!this.closing)
		{
			try
			{
				await action();
			}
			catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UriFormatException or COMException)
			{
				if (!this.closing)
				{
					WindowsUtility.ShowError(this, ex.Message);
				}
			}
		}
	}

	private sealed record HistoryEntry(MarkdownDocument Document, string? Fragment)
	{
		#region Scroll position

		internal (double X, double Y)? Position { get; set; }

		#endregion
	}

	#endregion
}
