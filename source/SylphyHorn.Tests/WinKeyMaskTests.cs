using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;
using SylphyHorn.Services;
using Xunit;

namespace SylphyHorn.Tests
{
	public sealed class WinKeyMaskTests
	{
		[Fact]
		public void StateDoesNotAskForMaskWithoutWinKey()
		{
			var state = new WinKeyMaskState();

			Assert.False(state.TryBeginMask());
		}

		[Theory]
		[InlineData(Keys.LWin)]
		[InlineData(Keys.RWin)]
		public void StateAsksForOneMaskPerHold(Keys winKey)
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(winKey);

			Assert.True(state.TryBeginMask());
			Assert.False(state.TryBeginMask());
		}

		[Fact]
		public void StateDoesNotAskAgainOnWinKeyAutoRepeat()
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(Keys.LWin);
			Assert.True(state.TryBeginMask());

			state.ProcessModifierDown(Keys.LWin);

			Assert.False(state.TryBeginMask());
		}

		[Fact]
		public void StateAsksAgainAfterWinKeyIsReleasedAndPressed()
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(Keys.LWin);
			Assert.True(state.TryBeginMask());

			state.ProcessModifierUp(Keys.LWin);
			Assert.False(state.TryBeginMask());

			state.ProcessModifierDown(Keys.LWin);
			Assert.True(state.TryBeginMask());
		}

		[Fact]
		public void StateAsksAgainWhenSecondWinKeyGoesDown()
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(Keys.LWin);
			Assert.True(state.TryBeginMask());

			state.ProcessModifierDown(Keys.RWin);
			Assert.True(state.TryBeginMask());

			state.ProcessModifierUp(Keys.LWin);
			Assert.False(state.TryBeginMask());
		}

		[Theory]
		[InlineData(Keys.LControlKey)]
		[InlineData(Keys.LMenu)]
		[InlineData(Keys.LShiftKey)]
		public void StateIgnoresOtherModifiers(Keys modifier)
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(modifier);

			Assert.False(state.TryBeginMask());

			state.ProcessModifierDown(Keys.LWin);
			state.ProcessModifierUp(modifier);

			Assert.True(state.TryBeginMask());
		}

		[Fact]
		public void StateClearForgetsHeldWinKey()
		{
			var state = new WinKeyMaskState();
			state.ProcessModifierDown(Keys.LWin);

			state.Clear();

			Assert.False(state.TryBeginMask());
		}

		[Fact]
		public void DetectorSendsOneMaskWhenWinShortcutIsSuppressed()
		{
			var maskCount = 0;
			using (var detector = new ShortcutKeyDetector(() => maskCount++))
			{
				detector.KeyPressed += (sender, args) => args.Handled = true;
				detector.KeyUp += (sender, args) => args.Handled = true;

				Assert.False(Down(detector, Keys.LWin));
				Assert.Equal(0, maskCount);

				Assert.True(Down(detector, Keys.D2));
				Assert.Equal(1, maskCount);

				Assert.True(Down(detector, Keys.D2));
				Assert.True(Up(detector, Keys.D2));
				Assert.Equal(1, maskCount);

				Assert.False(Up(detector, Keys.LWin));
				Assert.Equal(1, maskCount);
			}
		}

		[Fact]
		public void DetectorSendsMaskAgainForNextWinKeyHold()
		{
			var maskCount = 0;
			using (var detector = new ShortcutKeyDetector(() => maskCount++))
			{
				detector.KeyPressed += (sender, args) => args.Handled = true;

				Down(detector, Keys.LWin);
				Down(detector, Keys.D2);
				Up(detector, Keys.D2);
				Up(detector, Keys.LWin);

				Down(detector, Keys.LWin);
				Down(detector, Keys.D3);

				Assert.Equal(2, maskCount);
			}
		}

		[Fact]
		public void DetectorSendsMaskWhenOnlyKeyUpIsSuppressed()
		{
			var maskCount = 0;
			using (var detector = new ShortcutKeyDetector(() => maskCount++))
			{
				detector.KeyUp += (sender, args) => args.Handled = true;

				Assert.False(Down(detector, Keys.D2));
				Down(detector, Keys.LWin);
				Assert.Equal(0, maskCount);

				Assert.True(Up(detector, Keys.D2));
				Assert.Equal(1, maskCount);
			}
		}

		[Fact]
		public void DetectorDoesNotSendMaskWhenKeyIsNotSuppressed()
		{
			var maskCount = 0;
			using (var detector = new ShortcutKeyDetector(() => maskCount++))
			{
				detector.KeyPressed += (sender, args) => { };

				Down(detector, Keys.LWin);

				Assert.False(Down(detector, Keys.D2));
				Assert.False(Up(detector, Keys.D2));
				Assert.Equal(0, maskCount);
			}
		}

		[Fact]
		public void DetectorDoesNotSendMaskWithoutWinKey()
		{
			var maskCount = 0;
			using (var detector = new ShortcutKeyDetector(() => maskCount++))
			{
				detector.KeyPressed += (sender, args) => args.Handled = true;

				Down(detector, Keys.LControlKey);
				Down(detector, Keys.LMenu);

				Assert.True(Down(detector, Keys.D2));
				Assert.Equal(0, maskCount);
			}
		}

		[Fact]
		public void DetectorKeepsKeySuppressedWhenMaskCannotBeSent()
		{
			using (var detector = new ShortcutKeyDetector(() => throw new InvalidOperationException()))
			{
				detector.KeyPressed += (sender, args) => args.Handled = true;
				Down(detector, Keys.LWin);

				var suppressed = false;
				var exception = Record.Exception(() => suppressed = Down(detector, Keys.D2));

				Assert.Null(exception);
				Assert.True(suppressed);
			}
		}

		[Fact]
		public void DetectorRejectsMissingMaskSender()
		{
			Assert.Throws<ArgumentNullException>(() => new ShortcutKeyDetector(null));
		}

		[Fact]
		public void DeferredSenderRunsAfterCallerReturnsAndBeforeQueuedActions()
		{
			var order = new List<string>();
			var ranInsideCaller = true;

			RunOnDispatcherThread(dispatcher =>
			{
				var sender = ShortcutKeyDetector.CreateDeferredWinKeyMaskSender(
					dispatcher,
					() => order.Add("mask"));

				dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => order.Add("action")));
				sender();
				ranInsideCaller = order.Count > 0;

				dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
			});

			Assert.False(ranInsideCaller);
			Assert.Equal(new[] { "mask", "action" }, order);
		}

		[Fact]
		public void DeferredSenderRejectsMissingArguments()
		{
			RunOnDispatcherThread(dispatcher =>
			{
				Assert.Throws<ArgumentNullException>(
					() => ShortcutKeyDetector.CreateDeferredWinKeyMaskSender(null, () => { }));
				Assert.Throws<ArgumentNullException>(
					() => ShortcutKeyDetector.CreateDeferredWinKeyMaskSender(dispatcher, null));
			});
		}

		private static void RunOnDispatcherThread(Action<Dispatcher> body)
		{
			ExceptionDispatchInfo failure = null;
			var thread = new Thread(() =>
			{
				var dispatcher = Dispatcher.CurrentDispatcher;
				try
				{
					body(dispatcher);
				}
				catch (Exception ex)
				{
					failure = ExceptionDispatchInfo.Capture(ex);
				}
				finally
				{
					dispatcher.InvokeShutdown();
				}
			});
			thread.SetApartmentState(ApartmentState.STA);
			thread.IsBackground = true;
			thread.Start();
			Assert.True(thread.Join(TimeSpan.FromSeconds(30)));

			failure?.Throw();
		}

		private static bool Down(ShortcutKeyDetector detector, Keys key)
		{
			var args = new KeyEventArgs(key);
			detector.InterceptorOnKeyDown(detector, args);
			return args.SuppressKeyPress;
		}

		private static bool Up(ShortcutKeyDetector detector, Keys key)
		{
			var args = new KeyEventArgs(key);
			detector.InterceptorOnKeyUp(detector, args);
			return args.SuppressKeyPress;
		}
	}
}
