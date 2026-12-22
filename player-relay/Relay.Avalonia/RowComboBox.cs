using Avalonia.Controls;
using Avalonia.Input;

namespace ReVerse.Relay.Desktop;

public sealed class RowComboBox : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsDropDownOpen)
            base.OnPointerWheelChanged(e);
    }
}
