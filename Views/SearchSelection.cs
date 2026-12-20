using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace RetailERP.Views;

public partial class MainWindow
{
    // Keep typing in the search box while moving the highlight between results.
    // Only the main button of each product row participates, not pack/lot actions.
    sealed class SearchSelection
    {
        readonly List<Button> choices = new();
        int current = -1;

        public void Clear()
        {
            choices.Clear();
            current = -1;
        }

        public Button Add(Button choice)
        {
            choices.Add(choice);
            return choice;
        }

        public void Highlight(int index)
        {
            if (choices.Count == 0) return;
            if (current >= 0) choices[current].Classes.Remove("primary");
            current = Math.Max(0, Math.Min(index, choices.Count - 1));
            var target = choices[current];
            target.Classes.Add("primary");
            Dispatcher.UIThread.Post(() =>
            {
                if (current >= 0 && choices[current] == target && target.IsEffectivelyVisible)
                    target.BringIntoView();
            }, DispatcherPriority.Loaded);
        }

        public void Move(Key key)
        {
            if (current < 0) Highlight(key == Key.Down ? 0 : choices.Count - 1);
            else Highlight(current + (key == Key.Down ? 1 : -1));
        }

        public void Accept()
        {
            if (current < 0) return;
            var target = choices[current];
            if (target.IsEffectivelyEnabled)
                target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    void SearchKeys(TextBox input, Action<Key> handle)
    {
        input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (busy || e.Handled || e.KeyModifiers != KeyModifiers.None ||
                e.Key is not (Key.Up or Key.Down or Key.Enter or Key.Escape)) return;
            e.Handled = true;
            Guard(() => handle(e.Key));
        }, RoutingStrategies.Tunnel);
    }
}
