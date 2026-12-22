using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SylphyHorn.Services.Mouse;

namespace SylphyHorn.Services
{
	internal sealed class MouseShortcutState
	{
		private readonly HashSet<Keys> _pressedButtons = new HashSet<Keys>();
		private readonly HashSet<Keys> _suppressedButtons = new HashSet<Keys>();

		internal bool TryProcessButtonDown(
			Keys keyCode,
			Func<Keys, ICollection<Keys>, bool> publish,
			ref bool handled)
		{
			if (!IsButton(keyCode))
			{
				return false;
			}

			handled = publish(keyCode, this._pressedButtons);
			this._pressedButtons.Add(keyCode);
			if (handled)
			{
				this._suppressedButtons.Add(keyCode);
			}
			else
			{
				this._suppressedButtons.Remove(keyCode);
			}

			return true;
		}

		internal bool TryProcessButtonUp(
			Keys keyCode,
			Func<Keys, ICollection<Keys>, bool> publish,
			ref bool handled)
		{
			if (!IsButton(keyCode))
			{
				return false;
			}

			this._pressedButtons.Remove(keyCode);
			var downWasSuppressed = this._suppressedButtons.Remove(keyCode);
			publish(keyCode, this._pressedButtons);

			// Suppress the up only when its down was suppressed. Matching the remaining buttons
			// instead can swallow the up of a delivered down and leave the button logically pressed.
			handled = downWasSuppressed;

			if (this._pressedButtons.Count > 0)
			{
				this._pressedButtons.Remove((Keys)Stroke.WheelDown);
				this._pressedButtons.Remove((Keys)Stroke.WheelUp);
			}

			return true;
		}

		internal bool TryProcessWheel(
			Stroke stroke,
			Keys keyCode,
			Func<Keys, ICollection<Keys>, bool> publish,
			ref bool handled)
		{
			if (this._pressedButtons.Count == 0
				|| (stroke != Stroke.WheelDown && stroke != Stroke.WheelUp))
			{
				return false;
			}

			handled = publish(keyCode, this._pressedButtons);
			this._pressedButtons.Add(keyCode);
			return true;
		}

		/// <summary>
		/// Lets the up of a button pass because its withheld down has been delivered after all.
		/// </summary>
		internal void MarkDelivered(Keys keyCode)
		{
			this._suppressedButtons.Remove(keyCode);
		}

		internal void Clear()
		{
			this._pressedButtons.Clear();
			this._suppressedButtons.Clear();
		}

		private static bool IsButton(Keys keyCode)
		{
			return Keys.LButton <= keyCode
				&& keyCode <= Keys.XButton2
				&& keyCode != Keys.Cancel;
		}
	}
}
