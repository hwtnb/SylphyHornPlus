using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using System.Windows.Threading;
using SylphyHorn.Interop;
using SylphyHorn.Services.Mouse;

namespace SylphyHorn.Services
{
	/// <summary>
	/// Provides the function to detect a shortcut key ([modifier key(s)] + [key] style) by use of global key hook.
	/// </summary>
	public class ShortcutKeyDetector : IDisposable
	{
		private readonly HashSet<Keys> _pressedModifiers = new HashSet<Keys>();
		private readonly MouseShortcutState _mouseState = new MouseShortcutState();
		private readonly WinKeyMaskState _winKeyMask = new WinKeyMaskState();
		private readonly Action _sendWinKeyMask;
		private readonly Func<Keys, ICollection<Keys>, bool> _publishButtonPressed;
		private readonly Func<Keys, ICollection<Keys>, bool> _publishButtonUp;
		private readonly KeyboardInterceptor _keyInterceptor = new KeyboardInterceptor();
		private readonly MouseInterceptor _mouseInterceptor = new MouseInterceptor();

		private bool _started;
		private bool _suspended;
		private bool _disposed;

		/// <summary>
		/// Occurs when detects a shortcut key.
		/// </summary>
		public event EventHandler<ShortcutKeyPressedEventArgs> KeyPressed;
		public event EventHandler<ShortcutKeyPressedEventArgs> KeyUp;
		public event EventHandler<ShortcutKeyPressedEventArgs> ButtonPressed;
		public event EventHandler<ShortcutKeyPressedEventArgs> ButtonUp;

		public ShortcutKeyDetector()
			: this(CreateDeferredWinKeyMaskSender(Dispatcher.CurrentDispatcher, SendWinKeyMask))
		{
		}

		internal ShortcutKeyDetector(Action sendWinKeyMask)
		{
			this._sendWinKeyMask = sendWinKeyMask ?? throw new ArgumentNullException(nameof(sendWinKeyMask));
			this._publishButtonPressed = this.PublishButtonPressed;
			this._publishButtonUp = this.PublishButtonUp;
			this._keyInterceptor.KeyDown += this.InterceptorOnKeyDown;
			this._keyInterceptor.KeyUp += this.InterceptorOnKeyUp;
			this._mouseInterceptor.MouseDown += this.InterceptorOnMouseDown;
			this._mouseInterceptor.MouseUp += this.InterceptorOnMouseUp;
			this._mouseInterceptor.WheelDown += this.InterceptorOnMouseWheel;
			this._mouseInterceptor.WheelUp += this.InterceptorOnMouseWheel;
		}

		public void Start()
		{
			if (this._disposed)
			{
				throw new ObjectDisposedException(nameof(ShortcutKeyDetector));
			}

			if (!this._started)
			{
				this._keyInterceptor.StartCapturing();
				try
				{
					this._mouseInterceptor.StartCapturing();
				}
				catch (Exception startException)
				{
					try
					{
						this._keyInterceptor.StopCapturing();
					}
					catch (Exception rollbackException)
					{
						try
						{
							startException.Data["KeyboardHookRollbackException"] = rollbackException;
						}
						catch
						{
							// Never replace the original mouse hook failure.
						}
					}

					throw;
				}

				this._started = true;
			}

			this._suspended = false;
		}

		public void Stop()
		{
			this._suspended = true;
			this._pressedModifiers.Clear();
			this._winKeyMask.Clear();
			this._mouseState.Clear();
		}

		internal void InterceptorOnKeyDown(object sender, KeyEventArgs args)
		{
			if (this._suspended) return;

			if (args.KeyCode.IsModifyKey())
			{
				this._pressedModifiers.Add(args.KeyCode);
				this._winKeyMask.ProcessModifierDown(args.KeyCode);
			}
			else
			{
				var pressedEventArgs = new ShortcutKeyPressedEventArgs(args.KeyCode, this._pressedModifiers);
				this.KeyPressed?.Invoke(this, pressedEventArgs);
				if (pressedEventArgs.Handled)
				{
					args.SuppressKeyPress = true;
					this.MaskWinKeyIfNeeded();
				}
			}
		}

		internal void InterceptorOnKeyUp(object sender, KeyEventArgs args)
		{
			if (this._suspended) return;

			//if (this._pressedModifiers.Count == 0) return;

			if (args.KeyCode.IsModifyKey())
			{
				this._pressedModifiers.Remove(args.KeyCode);
				this._winKeyMask.ProcessModifierUp(args.KeyCode);
			}
			else
			{
				var pressedEventArgs = new ShortcutKeyPressedEventArgs(args.KeyCode, this._pressedModifiers);
				this.KeyUp?.Invoke(this, pressedEventArgs);
				if (pressedEventArgs.Handled)
				{
					args.SuppressKeyPress = true;
					this.MaskWinKeyIfNeeded();
				}
			}
		}

		// A suppressed key never reaches the shell. If a Windows key is held, the shell would
		// see it pressed and released alone and open the Start menu, so one mask key is sent.
		private void MaskWinKeyIfNeeded()
		{
			if (!this._winKeyMask.TryBeginMask())
			{
				return;
			}

			try
			{
				this._sendWinKeyMask();
			}
			catch (Exception ex)
			{
				// The shortcut key stays suppressed even if the mask key cannot be sent.
				Debug.WriteLine(ex);
			}
		}

		// The mask key is not sent from inside the hook callback. It is queued on the thread
		// that owns the hooks, ahead of the shortcut's own action, so that it is sent as soon
		// as the callback has returned and before the Windows key can be released.
		internal static Action CreateDeferredWinKeyMaskSender(Dispatcher dispatcher, Action send)
		{
			if (dispatcher == null) throw new ArgumentNullException(nameof(dispatcher));
			if (send == null) throw new ArgumentNullException(nameof(send));

			return () => dispatcher.BeginInvoke(DispatcherPriority.Send, send);
		}

		private static void SendWinKeyMask()
		{
			try
			{
				InputInjector.SendWinKeyMask();
			}
			catch (Exception ex)
			{
				// A failed mask must not become an unhandled dispatcher exception.
				Debug.WriteLine(ex);
			}
		}

		private void InterceptorOnMouseDown(ref MouseState state)
		{
			if (this._suspended) return;

			this._mouseState.TryProcessButtonDown(
				state.KeyCode,
				this._publishButtonPressed,
				ref state.Handled);
		}

		private void InterceptorOnMouseUp(ref MouseState state)
		{
			if (this._suspended) return;

			this._mouseState.TryProcessButtonUp(
				state.KeyCode,
				this._publishButtonUp,
				ref state.Handled);
		}

		private void InterceptorOnMouseWheel(ref MouseState state)
		{
			if (this._suspended) return;

			this._mouseState.TryProcessWheel(
				state.Stroke,
				state.KeyCode,
				this._publishButtonPressed,
				ref state.Handled);
		}

		private bool PublishButtonPressed(Keys keyCode, ICollection<Keys> modifiers)
		{
			var pressedEventArgs = new ShortcutKeyPressedEventArgs(keyCode, modifiers);
			this.ButtonPressed?.Invoke(this, pressedEventArgs);
			return pressedEventArgs.Handled;
		}

		private bool PublishButtonUp(Keys keyCode, ICollection<Keys> modifiers)
		{
			var pressedEventArgs = new ShortcutKeyPressedEventArgs(keyCode, modifiers);
			this.ButtonUp?.Invoke(this, pressedEventArgs);
			return pressedEventArgs.Handled;
		}

		public void Dispose()
		{
			if (this._disposed)
			{
				return;
			}

			Exception exception = null;
			try
			{
				this._keyInterceptor.Dispose();
			}
			catch (Exception ex)
			{
				exception = ex;
			}

			try
			{
				this._mouseInterceptor.Dispose();
			}
			catch (Exception ex)
			{
				if (exception == null)
				{
					exception = ex;
				}
			}

			if (exception != null)
			{
				ExceptionDispatchInfo.Capture(exception).Throw();
			}

			this._started = false;
			this._suspended = true;
			this._pressedModifiers.Clear();
			this._winKeyMask.Clear();
			this._mouseState.Clear();
			this._disposed = true;
		}
	}
}
