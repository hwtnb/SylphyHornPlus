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
	/// <remarks>
	/// The Process methods run inside the low level mouse hook. Calling SendInput there can block the
	/// hook thread in the kernel for good, and then the process cannot even be terminated. They must
	/// only post a replay, which runs on the same thread after the hook has returned.
	/// </remarks>
	internal sealed class MouseShortcutInput
	{
		internal const int DragThreshold = 8;

		private readonly MouseShortcutState _state = new MouseShortcutState();
		private readonly Func<Keys, ICollection<Keys>, bool> _publishPressed;
		private readonly Func<Keys, ICollection<Keys>, bool> _publishUp;
		private readonly Action<RightButtonReplay> _replay;
		private readonly Action<Action> _post;
		private bool _deferRequested;
		private bool _rightDownPending;
		private object _postedDown;
		private int _pendingX;
		private int _pendingY;

		internal MouseShortcutInput(
			Func<Keys, ICollection<Keys>, ShortcutKeyPressedEventArgs> pressed,
			Func<Keys, ICollection<Keys>, ShortcutKeyPressedEventArgs> up,
			Action<RightButtonReplay> replay,
			Action<Action> post)
		{
			this._publishPressed = (key, modifiers) =>
			{
				var args = pressed(key, modifiers);
				this._deferRequested = !args.Handled && args.DeferRequested;
				return args.Handled || this._deferRequested;
			};
			this._publishUp = (key, modifiers) => up(key, modifiers).Handled;
			this._replay = replay;
			this._post = post;
		}

		internal void ProcessButtonDown(Keys keyCode, int x, int y, ref bool handled)
		{
			this._deferRequested = false;
			if (keyCode == Keys.RButton) this.CancelWithheldDown();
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

			// A posted down that has not been sent yet is still withheld, so this up was suppressed too.
			if (keyCode == Keys.RButton && this.IsDownWithheld)
			{
				this.CancelWithheldDown();
				this._post(() => this._replay(RightButtonReplay.Click));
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
				this.PostPendingDown();
			}
		}

		/// <summary>
		/// Forgets all buttons. Must not be called from the mouse hook, because it may replay at once.
		/// </summary>
		internal void Clear()
		{
			// The physical up will pass through once detection stops, so it needs a matching down.
			if (this.IsDownWithheld) this.DeliverWithheldDown();
			this._state.Clear();
		}

		private bool IsDownWithheld => this._rightDownPending || this._postedDown != null;

		private void ResolvePendingByOtherInput(bool usedByShortcut)
		{
			if (usedByShortcut)
			{
				this.CancelWithheldDown();
			}
			else if (this._rightDownPending)
			{
				this.PostPendingDown();
			}
		}

		private void PostPendingDown()
		{
			var posted = new object();
			this._rightDownPending = false;
			this._postedDown = posted;
			this._post(() =>
			{
				// Skip when the button was released, used by a shortcut, or pressed again meanwhile.
				if (this._postedDown == posted) this.DeliverWithheldDown();
			});
		}

		private void CancelWithheldDown()
		{
			this._rightDownPending = false;
			this._postedDown = null;
		}

		private void DeliverWithheldDown()
		{
			this.CancelWithheldDown();
			this._state.MarkDelivered(Keys.RButton);
			this._replay(RightButtonReplay.Down);
		}
	}
}
