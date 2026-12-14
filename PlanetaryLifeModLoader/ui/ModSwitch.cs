using System;
using Godot;

namespace PlanetaryLife.Modding.Ui;

/// <summary>Game-styled toggle switch with a smooth animation. Reacts to the mouse, Enter/Space and the gamepad (ui_accept).</summary>
public partial class ModSwitch : Control
{
	private static readonly Color TrackOff = new Color(0.258f, 0.141f, 0.2f);
	private static readonly Color BorderOff = new Color(0.357f, 0.192f, 0.22f);
	private static readonly Color KnobOff = new Color(0.62f, 0.58f, 0.58f);
	private static readonly Color TrackOn = new Color(0.16f, 0.4f, 0.33f);
	private static readonly Color BorderOn = new Color(0.65f, 0.99f, 0.86f);
	private static readonly Color KnobOn = new Color(1f, 1f, 1f);

	private bool _value;
	private float _t;

	public event Action<bool>? Toggled;

	public bool Disabled { get; set; }

	public bool Value
	{
		get => _value;
		set
		{
			_value = value;
			_t = value ? 1f : 0f;
			QueueRedraw();
		}
	}

	public ModSwitch()
	{
		CustomMinimumSize = new Vector2(46f, 24f);
		FocusMode = FocusModeEnum.All;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		SizeFlagsVertical = SizeFlags.ShrinkCenter;
		SetProcess(false);
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (Disabled)
		{
			return;
		}
		if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } || @event.IsActionPressed("ui_accept"))
		{
			Flip();
			AcceptEvent();
		}
	}

	private void Flip()
	{
		_value = !_value;
		SetProcess(true);
		Toggled?.Invoke(_value);
	}

	public override void _Process(double delta)
	{
		float target = _value ? 1f : 0f;
		_t = Mathf.MoveToward(_t, target, (float)delta * 8f);
		if (Mathf.IsEqualApprox(_t, target))
		{
			_t = target;
			SetProcess(false);
		}
		QueueRedraw();
	}

	public override void _Draw()
	{
		Rect2 rect = new Rect2(Vector2.Zero, Size);
		Color track = TrackOff.Lerp(TrackOn, _t);
		Color border = BorderOff.Lerp(BorderOn, _t);
		float alpha = Disabled ? 0.45f : 1f;
		track.A = alpha;
		border.A = alpha;
		int radius = (int)(rect.Size.Y / 2f);
		DrawStyleBox(new StyleBoxFlat
		{
			BgColor = track,
			BorderColor = border,
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = radius,
			CornerRadiusTopRight = radius,
			CornerRadiusBottomLeft = radius,
			CornerRadiusBottomRight = radius
		}, rect);
		float knob = rect.Size.Y - 8f;
		float x = Mathf.Lerp(4f, rect.Size.X - 4f - knob, _t);
		Color knobColor = KnobOff.Lerp(KnobOn, _t);
		knobColor.A = alpha;
		int knobRadius = (int)(knob / 2f);
		DrawStyleBox(new StyleBoxFlat
		{
			BgColor = knobColor,
			CornerRadiusTopLeft = knobRadius,
			CornerRadiusTopRight = knobRadius,
			CornerRadiusBottomLeft = knobRadius,
			CornerRadiusBottomRight = knobRadius
		}, new Rect2(x, 4f, knob, knob));
		if (HasFocus())
		{
			DrawStyleBox(new StyleBoxFlat
			{
				BgColor = new Color(0, 0, 0, 0),
				BorderColor = new Color(1, 1, 1, 0.9f),
				BorderWidthLeft = 1,
				BorderWidthTop = 1,
				BorderWidthRight = 1,
				BorderWidthBottom = 1,
				CornerRadiusTopLeft = radius + 3,
				CornerRadiusTopRight = radius + 3,
				CornerRadiusBottomLeft = radius + 3,
				CornerRadiusBottomRight = radius + 3
			}, rect.Grow(3f));
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationFocusEnter || what == NotificationFocusExit)
		{
			QueueRedraw();
		}
	}
}
