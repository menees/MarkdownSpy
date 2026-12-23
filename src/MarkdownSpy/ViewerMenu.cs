namespace MarkdownSpy;

internal sealed class ViewerMenu : MenuStrip
{
	internal bool ForwardKey(Keys keyData)
	{
		ToolStripMenuItem? menu = null;
		if ((keyData & Keys.Modifiers) == Keys.Alt)
		{
			Keys key = keyData & Keys.KeyCode;
			if (key is >= Keys.A and <= Keys.Z)
			{
				menu = this.Items.OfType<ToolStripMenuItem>().FirstOrDefault(item => IsMnemonic((char)key, item.Text));
			}
		}

		bool handled = menu is not null;
		if (menu is not null)
		{
			ToolStripMenuItem topLevel = menu;
			this.BeginInvoke(() =>
			{
				this.Focus();
				topLevel.Select();
				topLevel.ShowDropDown();
				topLevel.DropDownItems.Cast<ToolStripItem>().FirstOrDefault(item => item.CanSelect && item.Enabled)?.Select();
			});
		}
		else if (FindShortcut(this.Items, keyData) is { } shortcut)
		{
			this.BeginInvoke(shortcut.PerformClick);
			handled = true;
		}

		return handled;
	}

	protected override void OnItemAdded(ToolStripItemEventArgs e)
	{
		base.OnItemAdded(e);
		if (e.Item is ToolStripMenuItem menu)
		{
			menu.DropDownOpening += (_, _) => this.Focus();
		}
	}

	protected override void OnMenuActivate(EventArgs e)
	{
		base.OnMenuActivate(e);
		this.Focus();
	}

	protected override void OnLostFocus(EventArgs e)
	{
		base.OnLostFocus(e);
		if (this.IsHandleCreated && !this.Disposing)
		{
			this.BeginInvoke(() =>
			{
				if (!this.Focused && !this.IsDisposed)
				{
					foreach (ToolStripMenuItem menu in this.Items.OfType<ToolStripMenuItem>())
					{
						menu.HideDropDown();
					}

					this.ProcessDialogKey(Keys.Escape);
				}
			});
		}
	}

	private static ToolStripMenuItem? FindShortcut(ToolStripItemCollection items, Keys keyData)
	{
		ToolStripMenuItem? match = null;
		foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>())
		{
			if (item.Enabled)
			{
				if (item.ShortcutKeys != Keys.None && item.ShortcutKeys == keyData)
				{
					match = item;
				}
				else if (item.HasDropDownItems)
				{
					match = FindShortcut(item.DropDownItems, keyData);
				}

				if (match is not null)
				{
					break;
				}
			}
		}

		return match;
	}
}
