using Cronk.Core.Desk;

namespace Cronk.App;

/// <summary>His menus, built from <see cref="DeskMenu"/>'s lines.</summary>
internal static class PetMenu
{
    public static ContextMenuStrip Build(IReadOnlyList<MenuLine> lines, Action<MenuLine> run)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        Fill(menu, lines, run);
        return menu;
    }

    /// <summary>Replaces <paramref name="menu"/>'s items with <paramref name="lines"/>.</summary>
    public static void Fill(ContextMenuStrip menu, IReadOnlyList<MenuLine> lines, Action<MenuLine> run)
    {
        foreach (var old in menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();   // disposing takes it out
        menu.Items.AddRange(lines.Select(line => Item(line, run)).ToArray());
    }

    private static ToolStripItem Item(MenuLine line, Action<MenuLine> run)
    {
        if (line.IsSeparator) return new ToolStripSeparator();
        var item = new ToolStripMenuItem(line.Title) { Enabled = line.Enabled, Checked = line.Checked };
        if (line.Submenu is { } submenu)
        {
            if (item.DropDown is ToolStripDropDownMenu drop) { drop.ShowImageMargin = false; drop.ShowCheckMargin = true; }
            item.DropDownItems.AddRange(submenu.Select(l => Item(l, run)).ToArray());
        }
        else if (line.Command != DeskCommand.None) item.Click += (_, _) => run(line);
        return item;
    }
}
