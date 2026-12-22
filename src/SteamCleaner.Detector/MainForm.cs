using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using SteamCleaner.Core;

namespace SteamCleaner.Detector
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(31, 78, 121);
        private static readonly Color Found = Color.FromArgb(24, 110, 60);
        private static readonly Color Missing = Color.FromArgb(105, 105, 105);

        private readonly Label status = new Label();
        private readonly TreeView tree = new TreeView();
        private readonly Button again = new Button();
        private readonly Button copy = new Button();
        private IReadOnlyList<LauncherReport> reports;

        public MainForm()
        {
            Text = "Steam Cleaner: deteção de jogos";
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
                Text = "Esta versão só procura e mostra. Não apaga nem altera nada."
            };

            tree.Dock = DockStyle.Fill;
            tree.BorderStyle = BorderStyle.FixedSingle;
            tree.ShowLines = false;
            tree.ItemHeight = 26;
            tree.HideSelection = false;
            tree.ShowNodeToolTips = true;
            tree.AccessibleName = "Launchers e jogos encontrados";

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
            layout.Controls.Add(tree, 0, 2);
            layout.Controls.Add(buttons, 0, 3);
            Controls.Add(layout);

            Shown += async (s, e) => await Scan();
        }

        private async Task Scan()
        {
            again.Enabled = copy.Enabled = false;
            tree.Nodes.Clear();
            status.Text = "A procurar...";
            var progress = new Progress<string>(name =>
            {
                if (!again.Enabled) status.Text = "A procurar: " + name;
            });
            try
            {
                reports = await Task.Run(() =>
                    new LauncherScanner(new WindowsSystemView()).Scan(((IProgress<string>) progress).Report));
                Show(reports);
                copy.Enabled = true;
            }
            catch (Exception e)
            {
                status.Text = "A procura falhou";
                MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            again.Enabled = true;
        }

        private void Show(IReadOnlyList<LauncherReport> results)
        {
            tree.BeginUpdate();
            foreach (var report in results)
            {
                var node = tree.Nodes.Add(ReportText.Headline(report));
                node.ForeColor = report.Status == LauncherStatus.Found ? Found : Missing;
                foreach (var game in report.Games)
                    node.Nodes.Add(game.Name + "   (" + game.Path + ")").ToolTipText = game.Path;
                if (report.Notes.Count == 0) continue;
                var details = node.Nodes.Add("Detalhes da procura");
                details.ForeColor = Missing;
                foreach (var note in report.Notes) details.Nodes.Add(note).ToolTipText = note;
                if (report.Status == LauncherStatus.NoGames) details.Expand();
            }
            foreach (TreeNode node in tree.Nodes) node.Expand();
            tree.EndUpdate();
            if (tree.Nodes.Count > 0) tree.Nodes[0].EnsureVisible();
            status.Text = ReportText.Summary(results);
        }

        private void CopyReport()
        {
            try
            {
                Clipboard.SetText(ReportText.Build(reports,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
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
