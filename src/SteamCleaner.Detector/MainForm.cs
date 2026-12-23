using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using SteamCleaner.Core;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Detector
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(31, 78, 121);
        private static readonly Color Found = Color.FromArgb(24, 110, 60);
        private static readonly Color Review = Color.FromArgb(150, 82, 0);
        private static readonly Color Missing = Color.FromArgb(105, 105, 105);

        private readonly Label status = new Label();
        private readonly TreeView games = NewTree("Launchers e jogos encontrados");
        private readonly TreeView cleanup = NewTree("Simulação de limpeza");
        private readonly Button again = new Button();
        private readonly Button copy = new Button();
        private IReadOnlyList<LauncherReport> reports;
        private CleanupPlan plan;

        public MainForm()
        {
            Text = "Steam Cleaner: simulação";
            Font = new Font("Segoe UI", 10F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(860, 600);
            MinimumSize = new Size(560, 400);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;

            status.AutoSize = true;
            status.Font = new Font(Font.FontFamily, 15F, FontStyle.Bold);
            status.ForeColor = Accent;
            status.Margin = new Padding(0, 0, 0, 2);

            var promise = new Label
            {
                AutoSize = true,
                ForeColor = Missing,
                Margin = new Padding(2, 0, 0, 10),
                Text = "Simulação: mostra o que podia ser limpo. Nada é apagado nem alterado."
            };

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
            tabs.TabPages.Add(NewPage("O que podia ser limpo", cleanup));
            tabs.TabPages.Add(NewPage("Jogos encontrados", games));

            again.Text = "Procurar de novo";
            again.Click += async (s, e) => await Scan();
            copy.Text = "Copiar relatório";
            copy.Click += (s, e) => CopyReport();
            foreach (var button in new[] { again, copy })
            {
                button.AutoSize = true;
                button.Padding = new Padding(10, 4, 10, 4);
                button.Margin = new Padding(8, 0, 0, 0);
            }

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 12, 0, 0)
            };
            buttons.Controls.Add(copy);
            buttons.Controls.Add(again);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(status, 0, 0);
            layout.Controls.Add(promise, 0, 1);
            layout.Controls.Add(tabs, 0, 2);
            layout.Controls.Add(buttons, 0, 3);
            Controls.Add(layout);

            Shown += async (s, e) => await Scan();
        }

        private static TreeView NewTree(string description) => new TreeView
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ShowLines = false,
            ItemHeight = 26,
            HideSelection = false,
            ShowNodeToolTips = true,
            AccessibleName = description
        };

        private static TabPage NewPage(string title, Control content)
        {
            var page = new TabPage(title) { BackColor = Color.White, Padding = new Padding(8) };
            page.Controls.Add(content);
            return page;
        }

        private async Task Scan()
        {
            again.Enabled = copy.Enabled = false;
            games.Nodes.Clear();
            cleanup.Nodes.Clear();
            status.Text = "A procurar...";
            var progress = new Progress<string>(name =>
            {
                if (!again.Enabled) status.Text = "A procurar: " + name;
            });
            try
            {
                var report = ((IProgress<string>) progress).Report;
                await Task.Run(() =>
                {
                    var system = new WindowsSystemView();
                    reports = new LauncherScanner(system).Scan(report);
                    plan = CleanupPlanner.Build(system, reports, report);
                });
                ShowGames();
                ShowPlan();
                copy.Enabled = true;
            }
            catch (Exception e)
            {
                status.Text = "A procura falhou";
                MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            again.Enabled = true;
        }

        private void ShowGames()
        {
            games.BeginUpdate();
            foreach (var report in reports)
            {
                var node = games.Nodes.Add(ReportText.Headline(report));
                node.ForeColor = report.Status == LauncherStatus.Found ? Found : Missing;
                foreach (var game in report.Games)
                    node.Nodes.Add(game.Name + "   (" + game.Path + ")").ToolTipText = game.Path;
                if (report.Notes.Count == 0) continue;
                var details = AddNotes(node.Nodes, "Detalhes da procura", report.Notes);
                if (report.Status == LauncherStatus.NoGames) details.Expand();
            }
            foreach (TreeNode node in games.Nodes) node.Expand();
            games.EndUpdate();
            if (games.Nodes.Count > 0) games.Nodes[0].EnsureVisible();
        }

        private void ShowPlan()
        {
            status.Text = ReportText.PlanSummary(plan);
            cleanup.BeginUpdate();
            foreach (var kind in plan.Items.GroupBy(i => i.Kind).OrderBy(g => g.Key))
            {
                var node = cleanup.Nodes.Add(ReportText.Title(kind.Key) + ": " + ReportText.Size(kind.Sum(i => i.Size)));
                node.ForeColor = Accent;
                node.Nodes.Add(ReportText.Explain(kind.Key)).ForeColor = Missing;
                foreach (var owner in kind.GroupBy(i => new { i.Owner, i.Caution }).OrderByDescending(g => g.Sum(i => i.Size)))
                {
                    var suggested = owner.Key.Caution == null;
                    var game = node.Nodes.Add(owner.Key.Owner + ": " + ReportText.Size(owner.Sum(i => i.Size)) +
                                              (suggested ? "" : "   (rever)"));
                    game.ForeColor = suggested ? Found : Review;
                    if (!suggested) game.Nodes.Add(owner.Key.Caution).ForeColor = Review;
                    foreach (var item in owner.OrderByDescending(i => i.Size))
                        game.Nodes.Add(item.Path + "   " + ReportText.Size(item.Size)).ToolTipText = item.Path;
                }
                node.Expand();
            }
            if (plan.Items.Count == 0) cleanup.Nodes.Add("Não encontrei nada para limpar.").ForeColor = Missing;
            if (plan.Notes.Count > 0) AddNotes(cleanup.Nodes, "Avisos da procura", plan.Notes).Expand();
            cleanup.EndUpdate();
            cleanup.Nodes[0].EnsureVisible();
        }

        private static TreeNode AddNotes(TreeNodeCollection nodes, string title, IEnumerable<string> notes)
        {
            var parent = nodes.Add(title);
            parent.ForeColor = Missing;
            foreach (var note in notes) parent.Nodes.Add(note).ToolTipText = note;
            return parent;
        }

        private void CopyReport()
        {
            try
            {
                Clipboard.SetText(ReportText.Build(reports,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), plan));
                MessageBox.Show(this, "Relatório copiado. Já o podes colar onde quiseres.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ExternalException)
            {
                MessageBox.Show(this, "Outro programa está a usar a área de transferência. Tenta outra vez.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
