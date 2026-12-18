using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using POS.WinUI.Core.Models;

namespace POS.WinUI.Core.Behaviors;

public static class MoneyInputBehavior
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(MoneyInputBehavior), new PropertyMetadata(false, OnChanged));
    public static bool GetIsEnabled(DependencyObject target) => (bool)target.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject target, bool value) => target.SetValue(IsEnabledProperty, value);

    private static void OnChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBox input) return;
        if ((bool)args.NewValue)
        {
            input.PreviewTextInput += OnTextInput;
            DataObject.AddPastingHandler(input, OnPaste);
        }
        else
        {
            input.PreviewTextInput -= OnTextInput;
            DataObject.RemovePastingHandler(input, OnPaste);
        }
    }

    private static void OnTextInput(object sender, TextCompositionEventArgs args) =>
        args.Handled = !MoneyInput.TryParse(args.Text, out _);

    private static void OnPaste(object sender, DataObjectPastingEventArgs args)
    {
        if (!args.DataObject.GetDataPresent(DataFormats.UnicodeText) ||
            !MoneyInput.TryParse(args.DataObject.GetData(DataFormats.UnicodeText) as string, out _))
            args.CancelCommand();
    }
}
