using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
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
        private readonly Label description = new Label();
        private readonly TreeView games = new TreeView();
        private readonly CheckTree cleanup = new CheckTree();
        private readonly Button again = NewButton("Procurar de novo");
        private readonly Button copy = NewButton("Copiar relatório");
        private readonly Button open = NewButton("Abrir pasta");
        private readonly Button clean = NewButton("Enviar para a Reciclagem");
        private IReadOnlyList<LauncherReport> reports;
        private CleanupPlan plan;
        private bool busy;

        public MainForm()
        {
            Text = "Steam Cleaner";
            Font = new Font("Segoe UI", 10F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(900, 660);
            MinimumSize = new Size(720, 460);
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
                Text = "Escolhe o que queres limpar. Vai tudo para a Reciclagem, de onde podes recuperar."
            };

            SetUpTree(games, "Launchers e jogos encontrados");
            SetUpTree(cleanup, "O que podes limpar");
            cleanup.SelectionChanged += (s, e) => UpdateButtons();
            cleanup.AfterSelect += (s, e) =>
            {
                description.Text = ((NodeInfo) e.Node.Tag).Description;
                UpdateButtons();
            };

            description.Dock = DockStyle.Bottom;
            description.Height = 52;
            description.Padding = new Padding(4, 8, 4, 0);
            description.ForeColor = Missing;

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
            var cleanupPage = NewPage("O que podes limpar");
            cleanupPage.Controls.Add(cleanup);
            cleanupPage.Controls.Add(description);
            var gamesPage = NewPage("Jogos encontrados");
            gamesPage.Controls.Add(games);
            tabs.TabPages.Add(cleanupPage);
            tabs.TabPages.Add(gamesPage);

            again.Click += async (s, e) => await Scan();
            copy.Click += (s, e) => CopyReport();
            open.Click += (s, e) => OpenFolder();
            clean.Click += async (s, e) => await Clean();

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 12, 0, 0)
            };
            buttons.Controls.AddRange(new Control[] { clean, open, copy, again });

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
            FormClosing += (s, e) => e.Cancel = busy && e.CloseReason == CloseReason.UserClosing;
        }

        private static Button NewButton(string text) => new Button
        {
            Text = text,
            AutoSize = true,
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(8, 0, 0, 0)
        };

        private static TabPage NewPage(string title)
            => new TabPage(title) { BackColor = Color.White, Padding = new Padding(8) };

        private static void SetUpTree(TreeView tree, string name)
        {
            tree.Dock = DockStyle.Fill;
            tree.BorderStyle = BorderStyle.None;
            tree.ShowLines = false;
            tree.ItemHeight = 26;
            tree.HideSelection = false;
            tree.ShowNodeToolTips = true;
            tree.AccessibleName = name;
        }

        private static CleanupPlan BuildPlan(out IReadOnlyList<LauncherReport> reports, Action<string> progress)
        {
            var system = new WindowsSystemView();
            reports = new LauncherScanner(system).Scan(progress);
            return CleanupPlanner.Build(system, reports, progress);
        }

        private async Task Scan()
        {
            SetBusy(true);
            games.Nodes.Clear();
            cleanup.Nodes.Clear();
            description.Text = "";
            try
            {
                var progress = Progress("A procurar");
                await Task.Run(() => plan = BuildPlan(out reports, progress));
                ShowGames();
                ShowPlan();
                status.Text = ReportText.PlanSummary(plan);
            }
            catch (Exception e)
            {
                plan = null;
                Fail("A procura falhou", e);
            }
            SetBusy(false);
        }

        private Action<string> Progress(string verb)
        {
            status.Text = verb + "...";
            return ((IProgress<string>) new Progress<string>(name =>
            {
                if (busy) status.Text = verb + ": " + name;
            })).Report;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            UseWaitCursor = value;
            cleanup.Enabled = !value;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            var size = busy ? 0 : cleanup.Ticked.Sum(i => i.Size);
            clean.Text = size > 0 ? "Enviar para a Reciclagem (" + ReportText.Size(size) + ")" : "Enviar para a Reciclagem";
            clean.Enabled = size > 0;
            again.Enabled = !busy;
            copy.Enabled = !busy && plan != null;
            open.Enabled = !busy && SelectedItem != null;
        }

        private CleanupItem SelectedItem => (cleanup.SelectedNode?.Tag as NodeInfo)?.Item;

        private void Fail(string what, Exception e)
        {
            status.Text = what;
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                if (report.Notes.Count > 0)
                {
                    var details = node.Nodes.Add("Detalhes da procura");
                    details.ForeColor = Missing;
                    foreach (var note in report.Notes) details.Nodes.Add(note).ToolTipText = note;
                    if (report.Status == LauncherStatus.NoGames) details.Expand();
                }
                if (report.Games.Count <= 20) node.Expand();
            }
            foreach (var note in plan.Notes) games.Nodes.Add("Aviso: " + note).ForeColor = Review;
            games.EndUpdate();
        }

        private void ShowPlan()
        {
            cleanup.BeginUpdate();
            foreach (var kind in plan.Items.GroupBy(i => i.Kind).OrderBy(g => g.Key))
            {
                var node = AddLine(cleanup.Nodes, ReportText.Title(kind.Key), kind, Accent, ReportText.Explain(kind.Key));
                if (kind.Key == CleanupKind.Leftovers)
                {
                    foreach (var group in kind.GroupBy(i => i.Contents).OrderBy(g => g.Key))
                    {
                        var guarded = group.Key != LeftoverContents.None;
                        var title = group.Key == LeftoverContents.Saves ? "Parecem ter saves"
                            : guarded ? "Parecem ter mods" : "Sem saves nem mods à vista";
                        var parent = AddLine(node.Nodes, title + " (" + group.Count() + ")", group, Review,
                            guarded ? "Só são escolhidas se carregares nelas. Confirma cada pasta primeiro." : group.First().Caution);
                        ((NodeInfo) parent.Tag).Guarded = guarded;
                        foreach (var item in group.OrderByDescending(i => i.Size)) AddItem(parent.Nodes, item, item.Owner);
                    }
                }
                else
                {
                    foreach (var owner in kind.GroupBy(i => new { i.Owner, i.Caution }).OrderByDescending(g => g.Sum(i => i.Size)))
                    {
                        var suggested = owner.Key.Caution == null;
                        var game = AddLine(node.Nodes, owner.Key.Owner + (suggested ? "" : " (rever)"), owner,
                            suggested ? Found : Review, owner.Key.Caution ?? ReportText.Explain(kind.Key));
                        foreach (var item in owner.OrderByDescending(i => i.Size)) AddItem(game.Nodes, item, item.Path);
                    }
                }
                node.Expand();
            }
            if (plan.Items.Count > 0)
            {
                cleanup.UpdateParents(false);
                cleanup.Nodes[0].EnsureVisible();
                description.Text = "Carrega numa linha para saberes o que é. Já estão escolhidos só os itens sugeridos.";
            }
            else
            {
                description.Text = "Não encontrei nada para limpar.";
            }
            cleanup.EndUpdate();
        }

        private static TreeNode AddLine(TreeNodeCollection nodes, string title, IEnumerable<CleanupItem> items, Color color, string text)
        {
            var node = nodes.Add(title + ": " + ReportText.Size(items.Sum(i => i.Size)));
            node.ForeColor = color;
            node.Tag = new NodeInfo { Description = text };
            return node;
        }

        private static void AddItem(TreeNodeCollection nodes, CleanupItem item, string title)
        {
            // Ticked before it joins the tree, so building the list does not look like a click.
            nodes.Add(new TreeNode(title + ": " + ReportText.Size(item.Size))
            {
                ToolTipText = item.Path,
                Tag = new NodeInfo { Item = item, Description = (item.Caution ?? ReportText.Explain(item.Kind)) + "\n" + item.Path },
                Checked = item.Suggested
            });
        }

        private async Task Clean()
        {
            var chosen = cleanup.Ticked.ToList();
            if (chosen.Count == 0 || !SteamIsClosed(chosen) || !Confirmed(chosen)) return;

            SetBusy(true);
            CleanupResult result = null;
            try
            {
                // Look again first: a game may have been installed or updated since the list was made.
                var checking = Progress("A confirmar");
                var current = await Task.Run(() => BuildPlan(out _, checking));
                result = await RunOnShellThread(chosen, current, Handle, Progress("A mover"));
            }
            catch (Exception e)
            {
                Fail("A limpeza falhou", e);
            }
            SetBusy(false);
            if (result != null) ShowResult(result);
            await Scan();
        }

        /// <summary>The Windows shell expects to be called from a thread of its own kind (STA).</summary>
        private static Task<CleanupResult> RunOnShellThread(IReadOnlyList<CleanupItem> chosen, CleanupPlan current,
            IntPtr owner, Action<string> progress)
        {
            var done = new TaskCompletionSource<CleanupResult>();
            var thread = new Thread(() =>
            {
                try
                {
                    done.SetResult(CleanupRunner.Run(new WindowsSystemView(), chosen, current,
                        new WindowsRecycleBin(owner), progress));
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        private bool SteamIsClosed(IEnumerable<CleanupItem> chosen)
        {
            if (!chosen.Any(i => i.Kind != CleanupKind.Installers &&
                                 i.Path.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            while (Process.GetProcessesByName("steam").Length > 0)
            {
                if (MessageBox.Show(this, "Fecha primeiro a Steam (menu Steam, Sair) e carrega em Repetir.", Text,
                        MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return false;
            }
            return true;
        }

        private bool Confirmed(IReadOnlyList<CleanupItem> chosen)
        {
            var text = "Enviar " + chosen.Count + (chosen.Count == 1 ? " item" : " itens") + " (" +
                       ReportText.Size(chosen.Sum(i => i.Size)) + ") para a Reciclagem?";
            var guarded = chosen.Count(i => i.Contents != LeftoverContents.None);
            if (guarded > 0)
                text += "\n\nAtenção: " + guarded + (guarded == 1 ? " pasta parece" : " pastas parecem") + " ter saves ou mods.";
            text += "\n\nPodes recuperar tudo enquanto não esvaziares a Reciclagem. O espaço só fica livre depois de a esvaziares.";
            return MessageBox.Show(this, text, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                       MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void ShowResult(CleanupResult result)
        {
            var text = result.Moved + (result.Moved == 1 ? " item enviado" : " itens enviados") + " para a Reciclagem (" +
                       (result.Moved == 0 ? "0 KB" : ReportText.Size(result.MovedSize)) + ").";
            if (result.Problems.Count > 0)
            {
                text += "\n\nFicaram por mover " + result.Problems.Count + ":\n" + string.Join("\n", result.Problems.Take(8));
                if (result.Problems.Count > 8) text += "\n...";
            }
            MessageBox.Show(this, text, Text, MessageBoxButtons.OK,
                result.Problems.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private void OpenFolder()
        {
            var item = SelectedItem;
            if (item == null) return;
            try
            {
                Process.Start("explorer.exe", (item.IsFolder ? "" : "/select,") + "\"" + item.Path + "\"")?.Dispose();
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                Fail("Não consegui abrir a pasta", e);
            }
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
