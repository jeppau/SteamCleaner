using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Detector
{
    /// <summary>What a line of the tree stands for.</summary>
    internal sealed class NodeInfo
    {
        public string Description;
        public CleanupItem Item;

        /// <summary>Holds saves or mods: only ticked when the user clicks it, never through its parent.</summary>
        public bool Guarded;
    }

    /// <summary>Tree whose ticks follow from parent to children and back.</summary>
    internal sealed class CheckTree : TreeView
    {
        private const int DoubleClickMessage = 0x0203;
        private bool updating;

        public CheckTree()
        {
            CheckBoxes = true;
        }

        public event EventHandler SelectionChanged;

        public IEnumerable<CleanupItem> Ticked => All(Nodes).Where(n => n.Checked)
            .Select(n => ((NodeInfo) n.Tag).Item).Where(i => i != null);

        /// <summary>Applies the ticks of the items to the lines above them.</summary>
        public void UpdateParents(bool raise)
        {
            updating = true;
            foreach (TreeNode node in Nodes) SetFromChildren(node);
            updating = false;
            if (raise) SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Tick(TreeNode node, bool value)
        {
            updating = true;
            SetDown(node, value);
            updating = false;
            UpdateParents(true);
        }

        protected override void OnAfterCheck(TreeViewEventArgs e)
        {
            base.OnAfterCheck(e);
            if (!updating) Tick(e.Node, e.Node.Checked);
        }

        protected override void WndProc(ref Message m)
        {
            // A double click flips the box on screen without telling the program, so it is ignored.
            if (m.Msg == DoubleClickMessage)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private static void SetDown(TreeNode node, bool value)
        {
            node.Checked = value;
            foreach (TreeNode child in node.Nodes)
                if (!value || !((NodeInfo) child.Tag).Guarded) SetDown(child, value);
        }

        private static void SetFromChildren(TreeNode node)
        {
            if (node.Nodes.Count == 0) return;
            foreach (TreeNode child in node.Nodes) SetFromChildren(child);
            // Guarded lines do not count, or a parent could never show as ticked while they stay out.
            var children = node.Nodes.Cast<TreeNode>().ToList();
            var counted = children.Where(n => !((NodeInfo) n.Tag).Guarded).ToList();
            node.Checked = (counted.Count > 0 ? counted : children).All(n => n.Checked);
        }

        private static IEnumerable<TreeNode> All(TreeNodeCollection nodes)
            => nodes.Cast<TreeNode>().SelectMany(n => new[] { n }.Concat(All(n.Nodes)));
    }
}
