using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SylphyHorn.Services.Mouse;

namespace SylphyHorn.Services
{
	internal enum RightButtonReplay
	{
		Down,
		Click,
	}

	/// <summary>
	/// Decides which mouse input is suppressed. While the right button may still become the held button
	/// of a shortcut, its down is withheld so that the shortcut does not end in a context menu.
	/// </summary>
	internal sealed class MouseShortcutInput
	{
		internal const int DragThreshold = 8;

		private readonly MouseShortcutState _state = new MouseShortcutState();
		private readonly Func<Keys, ICollection<Keys>, bool> _publishPressed;
		private readonly Func<Keys, ICollection<Keys>, bool> _publishUp;
		private readonly Action<RightButtonReplay> _replay;
		private bool _deferRequested;
		private bool _rightDownPending;
		private int _pendingX;
		private int _pendingY;

		internal MouseShortcutInput(
			Func<Keys, ICollection<Keys>, ShortcutKeyPressedEventArgs> pressed,
			Func<Keys, ICollection<Keys>, ShortcutKeyPressedEventArgs> up,
			Action<RightButtonReplay> replay)
		{
			this._publishPressed = (key, modifiers) =>
			{
				var args = pressed(key, modifiers);
				this._deferRequested = !args.Handled && args.DeferRequested;
				return args.Handled || this._deferRequested;
			};
			this._publishUp = (key, modifiers) => up(key, modifiers).Handled;
			this._replay = replay;
		}

		internal void ProcessButtonDown(Keys keyCode, int x, int y, ref bool handled)
		{
			this._deferRequested = false;
			if (keyCode == Keys.RButton) this._rightDownPending = false;
			if (!this._state.TryProcessButtonDown(keyCode, this._publishPressed, ref handled)) return;

			if (keyCode == Keys.RButton)
			{
				this._rightDownPending = this._deferRequested;
				this._pendingX = x;
				this._pendingY = y;
				return;
			}

			this.ResolvePendingByOtherInput(handled);
		}

		internal void ProcessButtonUp(Keys keyCode, ref bool handled)
		{
			this._state.TryProcessButtonUp(keyCode, this._publishUp, ref handled);

			if (keyCode == Keys.RButton && this._rightDownPending)
			{
				this._rightDownPending = false;
				this._replay(RightButtonReplay.Click);
			}
		}

		internal void ProcessWheel(Stroke stroke, Keys keyCode, ref bool handled)
		{
			if (this._state.TryProcessWheel(stroke, keyCode, this._publishPressed, ref handled))
			{
				this.ResolvePendingByOtherInput(handled);
			}
		}

		internal void ProcessMove(int x, int y)
		{
			if (!this._rightDownPending) return;

			if (Math.Abs((long)x - this._pendingX) > DragThreshold
				|| Math.Abs((long)y - this._pendingY) > DragThreshold)
			{
				this.DeliverPendingDown();
			}
		}

		internal void Clear()
		{
			// The physical up will pass through once detection stops, so it needs a matching down.
			if (this._rightDownPending) this.DeliverPendingDown();
			this._state.Clear();
		}

		private void ResolvePendingByOtherInput(bool usedByShortcut)
		{
			if (!this._rightDownPending) return;

			if (usedByShortcut)
			{
				this._rightDownPending = false;
			}
			else
			{
				this.DeliverPendingDown();
			}
		}

		private void DeliverPendingDown()
		{
			this._rightDownPending = false;
			this._state.MarkDelivered(Keys.RButton);
			this._replay(RightButtonReplay.Down);
		}
	}
}
