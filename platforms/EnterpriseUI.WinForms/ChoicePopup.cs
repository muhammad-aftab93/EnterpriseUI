using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace EnterpriseUI.WinForms;

/// <summary>Drop-down used by the data controls to pick one of a list of values; hosts a themed list in a pop-up.</summary>
internal static class ChoicePopup
{
    public static ToolStripDropDown Show(Control owner, Rectangle anchor, IReadOnlyList<string> choices, string? current, Action<string> picked)
    {
        var list = new EnterpriseListControl { ItemHeight = 26, SelectionMode = ListSelectionMode.One, EmptyText = "No choices" };
        list.AddRange(choices.Cast<object>());
        var currentIndex = current is null ? -1 : choices.ToList().FindIndex(c => string.Equals(c, current, StringComparison.CurrentCultureIgnoreCase));
        list.SelectedIndex = currentIndex;

        var rowHeight = (int)Math.Round(26 * owner.DeviceDpi / 96f);
        var minWidth = (int)Math.Round(120 * owner.DeviceDpi / 96f);
        list.Width = Math.Max(anchor.Width, minWidth);
        list.Height = Math.Min(Math.Max(1, choices.Count), 8) * rowHeight + 2;

        var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
        var drop = new ToolStripDropDown { Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = true, AutoSize = true };
        drop.Items.Add(host);

        var done = false;
        void Pick(int index)
        {
            if (done || index < 0 || index >= choices.Count) return;
            done = true;
            drop.Close();
            picked(choices[index]);
        }

        list.ItemClick += (_, i) => Pick(i);
        list.ItemActivate += (_, i) => Pick(i);
        drop.Closed += (_, _) =>
        {
            if (owner.IsDisposed || owner.Disposing || !owner.IsHandleCreated)
            {
                drop.Dispose();
                list.Dispose();
                return;
            }

            try
            {
                owner.BeginInvoke(new Action(() =>
                {
                    drop.Dispose();
                    list.Dispose();
                }));
            }
            catch (InvalidOperationException)
            {
                drop.Dispose();
                list.Dispose();
            }
        };
        drop.Show(PopupLocation(owner, anchor, drop.GetPreferredSize(Size.Empty)));
        list.Focus();
        return drop;
    }

    /// <summary>Screen location for a pop-up of <paramref name="size"/> under <paramref name="anchor"/> (owner client coordinates); flips above or shifts when it would leave the monitor's working area.</summary>
    internal static Point PopupLocation(Control owner, Rectangle anchor, Size size)
    {
        var below = owner.PointToScreen(new Point(owner.RightToLeft == RightToLeft.Yes ? anchor.Right - size.Width : anchor.Left, anchor.Bottom + 1));
        var aboveY = owner.PointToScreen(new Point(0, anchor.Top)).Y - size.Height - 1;
        var area = Screen.FromControl(owner).WorkingArea;
        var y = below.Y + size.Height > area.Bottom && aboveY >= area.Top ? aboveY : below.Y;
        var x = Math.Max(area.Left, Math.Min(below.X, area.Right - size.Width));
        return new Point(x, Math.Max(area.Top, y));
    }
}
