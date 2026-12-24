using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SylphyHorn.Services;
using SylphyHorn.Services.Mouse;
using Xunit;

namespace SylphyHorn.Tests
{
	/// <summary>
	/// Drives the mouse decisions through the real <see cref="HookService"/> registration.
	/// </summary>
	public sealed class MouseShortcutInputTests
	{
		private static readonly ShortcutKey SwitchLeft = new ShortcutKey(Keys.LButton, Keys.RButton);
		private static readonly ShortcutKey SwitchRight = new ShortcutKey(Keys.RButton, Keys.LButton);

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ShortcutHeldWithTheRightButtonNeverReachesTheApplication(bool releaseRightFirst)
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				Assert.True(mouse.Down(Keys.RButton));
				Assert.True(mouse.Down(Keys.LButton));
				Assert.True(mouse.Up(releaseRightFirst ? Keys.RButton : Keys.LButton));
				Assert.True(mouse.Up(releaseRightFirst ? Keys.LButton : Keys.RButton));
				Assert.Empty(mouse.Replays);
			}
		}

		[Fact]
		public void PlainRightClickIsReplayedOnRelease()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				Assert.True(mouse.Down(Keys.RButton));
				mouse.Move(MouseShortcutInput.DragThreshold, -MouseShortcutInput.DragThreshold);
				Assert.Empty(mouse.Replays);
				Assert.True(mouse.Up(Keys.RButton));
				Assert.Equal(new[] { RightButtonReplay.Click }, mouse.Replays);
			}
		}

		[Theory]
		[InlineData(MouseShortcutInput.DragThreshold + 1, 0)]
		[InlineData(0, -MouseShortcutInput.DragThreshold - 1)]
		[InlineData(int.MinValue, int.MaxValue)]
		public void RightDragDeliversTheDownOnceAndTheRealUp(int x, int y)
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				mouse.Down(Keys.RButton);
				mouse.Move(x, y);
				mouse.Move(x, y);
				Assert.False(mouse.Up(Keys.RButton));
				Assert.Equal(new[] { RightButtonReplay.Down }, mouse.Replays);
			}
		}

		[Fact]
		public void UnrelatedButtonDeliversTheWithheldRightDown()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				mouse.Down(Keys.RButton);
				Assert.False(mouse.Down(Keys.MButton));
				Assert.Equal(new[] { RightButtonReplay.Down }, mouse.Replays);
				Assert.False(mouse.Up(Keys.RButton));
				Assert.False(mouse.Up(Keys.MButton));
			}
		}

		[Theory]
		[InlineData(Stroke.WheelUp, true)]
		[InlineData(Stroke.WheelDown, false)]
		public void WheelConsumesOrDeliversTheWithheldRightDown(Stroke stroke, bool matches)
		{
			using (var mouse = new Mouse(new ShortcutKey((Keys)Stroke.WheelUp, Keys.RButton)))
			{
				mouse.Down(Keys.RButton);
				Assert.Equal(matches, mouse.Wheel(stroke));
				Assert.Equal(matches ? new RightButtonReplay[0] : new[] { RightButtonReplay.Down }, mouse.Replays);
				Assert.Equal(matches, mouse.Up(Keys.RButton));
			}
		}

		[Fact]
		public void RightButtonIsNotWithheldWithoutAShortcutHoldingIt()
		{
			using (var mouse = new Mouse(SwitchRight))
			{
				Assert.False(mouse.Down(Keys.RButton));
				Assert.False(mouse.Up(Keys.RButton));
				Assert.Empty(mouse.Replays);
			}
		}

		[Fact]
		public void LeftButtonIsNeverWithheld()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				Assert.False(mouse.Down(Keys.LButton));
				Assert.True(mouse.Down(Keys.RButton));
				Assert.False(mouse.Up(Keys.LButton));
				Assert.True(mouse.Up(Keys.RButton));
				Assert.Empty(mouse.Replays);
			}
		}

		[Fact]
		public void ClearDeliversTheWithheldDownForThePhysicalUp()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight))
			{
				mouse.Down(Keys.RButton);
				mouse.Clear();
				mouse.Clear();
				Assert.Equal(new[] { RightButtonReplay.Down }, mouse.Replays);
				Assert.False(mouse.Up(Keys.RButton));
			}
		}

		[Fact]
		public void ReleaseBeforeThePostedDownRunsBecomesASingleClick()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight) { HoldPosted = true })
			{
				mouse.Down(Keys.RButton);
				mouse.Move(100, 0);
				Assert.True(mouse.Up(Keys.RButton));
				Assert.Empty(mouse.Replays);
				mouse.RunPosted();
				Assert.Equal(new[] { RightButtonReplay.Click }, mouse.Replays);
			}
		}

		[Fact]
		public void ShortcutBeforeThePostedDownRunsCancelsIt()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight) { HoldPosted = true })
			{
				mouse.Down(Keys.RButton);
				mouse.Move(100, 0);
				Assert.True(mouse.Down(Keys.LButton));
				mouse.RunPosted();
				Assert.True(mouse.Up(Keys.LButton));
				Assert.True(mouse.Up(Keys.RButton));
				mouse.RunPosted();
				Assert.Empty(mouse.Replays);
			}
		}

		[Fact]
		public void StalePostedDownDoesNotDeliverTheNextPress()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight) { HoldPosted = true })
			{
				mouse.Down(Keys.RButton);
				mouse.Move(100, 0);
				mouse.Up(Keys.RButton);
				mouse.Down(Keys.RButton);
				mouse.Move(100, 0);
				mouse.RunPosted();
				Assert.Equal(new[] { RightButtonReplay.Click, RightButtonReplay.Down }, mouse.Replays);
				Assert.False(mouse.Up(Keys.RButton));
			}
		}

		[Fact]
		public void ClearDeliversAPostedDownOnlyOnce()
		{
			using (var mouse = new Mouse(SwitchLeft, SwitchRight) { HoldPosted = true })
			{
				mouse.Down(Keys.RButton);
				mouse.Move(100, 0);
				mouse.Clear();
				mouse.RunPosted();
				Assert.Equal(new[] { RightButtonReplay.Down }, mouse.Replays);
			}
		}

		private sealed class Mouse : HookService.IHookDetector
		{
			private readonly MouseShortcutInput _input;
			private readonly HookService _service;
			private readonly Queue<Action> _posted = new Queue<Action>();
			private bool _inHook;

			internal Mouse(params ShortcutKey[] shortcuts)
			{
				this._input = new MouseShortcutInput(
					(key, modifiers) => this.Publish(this.ButtonPressed, key, modifiers),
					(key, modifiers) => this.Publish(this.ButtonUp, key, modifiers),
					replay =>
					{
						Assert.False(this._inHook, "SendInput must not run inside the mouse hook.");
						this.Replays.Add(replay);
					},
					this._posted.Enqueue);
				this._service = new HookService(this);
				foreach (var shortcut in shortcuts)
				{
					this._service.RegisterMouseAction(() => shortcut, _ => { });
				}
			}

			public event EventHandler<ShortcutKeyPressedEventArgs> KeyPressed { add { } remove { } }
			public event EventHandler<ShortcutKeyPressedEventArgs> KeyUp { add { } remove { } }
			public event EventHandler<ShortcutKeyPressedEventArgs> ButtonPressed;
			public event EventHandler<ShortcutKeyPressedEventArgs> ButtonUp;

			internal List<RightButtonReplay> Replays { get; } = new List<RightButtonReplay>();

			/// <summary>
			/// Gets or sets whether posted replays wait for <see cref="RunPosted"/>, as when the next
			/// input arrives before the dispatcher runs them.
			/// </summary>
			internal bool HoldPosted { get; set; }

			internal void RunPosted()
			{
				while (this._posted.Count > 0) this._posted.Dequeue()();
			}

			private void InHook(Action action)
			{
				this._inHook = true;
				try
				{
					action();
				}
				finally
				{
					this._inHook = false;
				}

				if (!this.HoldPosted) this.RunPosted();
			}

			internal bool Down(Keys key)
			{
				var handled = false;
				this.InHook(() => this._input.ProcessButtonDown(key, 0, 0, ref handled));
				return handled;
			}

			internal bool Up(Keys key)
			{
				var handled = false;
				this.InHook(() => this._input.ProcessButtonUp(key, ref handled));
				return handled;
			}

			internal bool Wheel(Stroke stroke)
			{
				var handled = false;
				this.InHook(() => this._input.ProcessWheel(stroke, (Keys)stroke, ref handled));
				return handled;
			}

			internal void Move(int x, int y) => this.InHook(() => this._input.ProcessMove(x, y));

			internal void Clear() => this._input.Clear();

			public void Start() { }

			public void Stop() { }

			public void Dispose() { }

			private ShortcutKeyPressedEventArgs Publish(EventHandler<ShortcutKeyPressedEventArgs> handler, Keys key, ICollection<Keys> modifiers)
			{
				var args = new ShortcutKeyPressedEventArgs(key, modifiers);
				handler?.Invoke(this, args);
				return args;
			}
		}
	}
}
