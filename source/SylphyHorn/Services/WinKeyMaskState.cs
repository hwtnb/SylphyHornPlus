using System.Collections.Generic;
using System.Windows.Forms;

namespace SylphyHorn.Services
{
	/// <summary>
	/// Tracks whether a held Windows key still needs a mask key.
	/// </summary>
	/// <remarks>
	/// The shell opens the Start menu when a Windows key is released and no other key was
	/// pressed since it went down. A suppressed shortcut key never reaches the shell, so a
	/// shortcut that uses only the Windows key as its modifier looks like a lone Windows key
	/// press. One other key press while the Windows key is held prevents this.
	/// </remarks>
	internal sealed class WinKeyMaskState
	{
		private readonly HashSet<Keys> _pressedWinKeys = new HashSet<Keys>();
		private bool _masked;

		internal void ProcessModifierDown(Keys keyCode)
		{
			if (!IsWinKey(keyCode))
			{
				return;
			}

			// Auto-repeat reports the same key again and must not ask for another mask.
			if (this._pressedWinKeys.Add(keyCode))
			{
				this._masked = false;
			}
		}

		internal void ProcessModifierUp(Keys keyCode)
		{
			if (!IsWinKey(keyCode))
			{
				return;
			}

			this._pressedWinKeys.Remove(keyCode);
			if (this._pressedWinKeys.Count == 0)
			{
				this._masked = false;
			}
		}

		/// <summary>
		/// Returns true when the caller has to send the mask key for the current hold.
		/// </summary>
		internal bool TryBeginMask()
		{
			if (this._pressedWinKeys.Count == 0 || this._masked)
			{
				return false;
			}

			this._masked = true;
			return true;
		}

		internal void Clear()
		{
			this._pressedWinKeys.Clear();
			this._masked = false;
		}

		private static bool IsWinKey(Keys keyCode)
		{
			return keyCode == Keys.LWin || keyCode == Keys.RWin;
		}
	}
}
