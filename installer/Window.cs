using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Reflection;
[assembly: AssemblyTitle("Архолос • Русификатор 2.0.1")]
[assembly: AssemblyDescription("Русский текст, шрифт Train Studio и озвучка для польской версии Steam.")]
[assembly: AssemblyVersion("2.0.1.6")]

namespace ArcholosRu {
    sealed class Window : Form {
        readonly TextBox game = new TextBox(), bundle = new TextBox();
        readonly CheckBox reactions = new CheckBox();
        readonly ProgressBar bar = new ProgressBar();
        readonly Label status = new Label();
        readonly Button action = new Button(), restore = new Button();
        readonly LinkLabel release = new LinkLabel();
        readonly Panel fields = new Panel();
        bool busy;
        CancellationTokenSource download;
        const string Online="GitHub Releases  ·  скачать автоматически";
        static readonly Color Ink=Color.FromArgb(43,38,33), Brass=Color.FromArgb(110,69,20);
        [STAThread]
        static void Main() {
            using(var gate=new Mutex(false,@"Local\ArcholosRU27583160A")) {
                try { if (!gate.WaitOne(0)) { MessageBox.Show("Установщик уже открыт."); return; } }
                catch(AbandonedMutexException) { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Window());
            }
        }
        void Note(Control parent, string text, int x,int y,int w,int h,Font font,Color color) {
            var label=new Label { Text=text, ForeColor=color, Font=font, UseMnemonic=false };
            label.SetBounds(x,y,w,h);
            parent.Controls.Add(label);
        }
        void Row(string caption,TextBox path,int top,EventHandler click) {
            Note(fields,caption,0,top,570,21,new Font(Font,FontStyle.Bold),Ink);
            path.SetBounds(0,top+24,484,28);
            path.ReadOnly=true;
            path.BackColor=Color.White;
            path.TabStop=false;
            path.TextChanged+=delegate { path.SelectionStart=path.TextLength; path.ScrollToCaret(); };
            fields.Controls.Add(path);
            var pick=new Button {Text="Обзор…",UseVisualStyleBackColor=true};
            pick.SetBounds(494,top+22,92,30); pick.Click+=click;
            fields.Controls.Add(pick);
        }
        Window() {
            Text="Архолос  •  Русификатор " + Assembly.GetExecutingAssembly().GetName().Version;
            StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Segoe UI",10F);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(650,509);
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            BackColor=Color.FromArgb(248,246,241); ForeColor=Ink;
            var head=new Panel {BackColor=Ink}; head.SetBounds(0,0,650,94); Controls.Add(head);
            Note(head,"Версия " + Assembly.GetExecutingAssembly().GetName().Version,488,26,145,26,Font,Color.WhiteSmoke);
            Note(head,"Архолос  /  Русский язык",28,13,451,43,new Font("Georgia",20,FontStyle.Bold),Color.FromArgb(247,220,166));
            release.SetBounds(30,58,598,26);
            release.LinkColor=Color.WhiteSmoke; release.ActiveLinkColor=Color.Gold;
            release.Text="Проверяю обновления установщика на GitHub…";
            release.LinkClicked+=delegate {
                try { System.Diagnostics.Process.Start(Installer.Latest); }
                catch(Exception) { MessageBox.Show(this,"Откройте в браузере " + Installer.Latest); }
            };
            head.Controls.Add(release);
            fields.SetBounds(32,112,589,222); Controls.Add(fields);
            Row("Папка игры в Steam",game,0,delegate {
                using(var dlg=new FolderBrowserDialog {Description="Выберите папку Архолоса с Data и System", ShowNewFolderButton=false}) {
                    if(dlg.ShowDialog(this)==DialogResult.OK) { game.Text=dlg.SelectedPath; SelectGame(); }
                }
            });
            Row("Источник перевода и озвучки",bundle,67,delegate(object sender,EventArgs e) {
                var button=(Button)sender;
                if(bundle.Text!=Online) {
                    bundle.Text=Online;button.Text="Обзор…";UpdateState();return;
                }
                using(var dlg=new OpenFileDialog {Filter="Архив ZIP|*.zip",Title="Выберите "+Installer.Bundle}) {
                    try { dlg.FileName=Installer.FindBundle(); } catch(IOException) { }
                    if(dlg.ShowDialog(this)==DialogResult.OK) { bundle.Text=dlg.FileName; button.Text="Из сети"; UpdateState(); }
                }
            });
            reactions.Text="Установить также 274 синтетические реакции";
            reactions.Checked=true; reactions.SetBounds(0,134,582,27); fields.Controls.Add(reactions);
            Note(fields,"Оставьте в Steam польский язык (Polski). Русские меню, субтитры и речь включаются в игре. Для первой установки нужно до 2,56 ГБ.",0,171,582,51,Font,Ink);
            bar.SetBounds(32,342,586,8); Controls.Add(bar);
            status.SetBounds(30,365,589,57); status.UseMnemonic=false; Controls.Add(status);
            action.SetBounds(32,435,586,47); action.Font=new Font(Font,FontStyle.Bold);
            action.BackColor=Brass; action.ForeColor=Color.White; action.FlatStyle=FlatStyle.Flat;
            action.FlatAppearance.BorderSize=0; action.Click+=Run; Controls.Add(action);
            restore.SetBounds(418,435,200,47); restore.Text="Откатить установку";
            restore.UseVisualStyleBackColor=true; restore.Click+=Run; Controls.Add(restore);
            FormClosing+=delegate(object sender,FormClosingEventArgs e) { e.Cancel=busy; };
            Shown+=async delegate {
                try { game.Text=Installer.FindGame(); } catch(Exception) { game.Text=""; }
                bundle.Text=Online;
                SelectGame();
                try {
                    bool newer=await Task.Run(()=>Installer.CheckRelease());
                    if (IsDisposed) return;
                    release.Text=newer ? "Вышел новый установщик. Откройте GitHub и скачайте новый EXE" :
                        "Установщик актуален  ·  Открыть выпуск на GitHub";
                    if (newer) release.LinkColor=Color.Gold;
                } catch(Exception) {
                    if (!IsDisposed) release.Text="Проверка обновлений недоступна  ·  Открыть GitHub";
                }
            };
        }
        async void SelectGame() {
            UpdateState();
            string root=game.Text;
            if (root.Length==0) return;
            try {
                bool? selected=await Task.Run(()=> {
                    Installer.Validate(root,false);
                    return Installer.Installed(root) ? (bool?)Installer.UsesReactions(root) : null;
                });
                if (selected.HasValue && !IsDisposed && !busy && root==game.Text) reactions.Checked=selected.Value;
            }
            catch(Exception e) {
                if (!IsDisposed && !busy && root==game.Text) status.Text=e.Message;
            }
        }
        void UpdateState() {
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            reactions.Enabled=!installed;
            if (installed) reactions.Checked=File.Exists(Path.Combine(game.Text,"Data",Installer.Reactions));
            restore.Visible=restore.Enabled=installed;
            action.Width=installed ? restore.Left-action.Left-12 : bar.Width;
            action.Text=installed ? "Проверить и обновить" : "Установить русский язык";
            action.Enabled=game.TextLength>0 && bundle.TextLength>0;
            status.Text=installed ? "Закройте игру. Загрузятся только изменившиеся или недостающие файлы. Настройки и резервная копия сохранятся." :
                game.TextLength==0 ? "Укажите папку Архолоса в библиотеке Steam." :
                bundle.Text==Online ? "Закройте игру. Файлы со шрифтом Train Studio загрузятся с GitHub. Через «Обзор…» можно выбрать локальный ZIP." :
                "Закройте игру. Файлы ZIP будут проверены перед установкой. Прежние версии сохранятся для отката.";
        }
        void Report(int percent,string message) {
            BeginInvoke(new Action(delegate {
                status.Text=message;bar.Value=percent;
                if (percent>=75 && busy) { action.Enabled=false;action.Text="Установка или откат…"; }
            }));
        }
        async void Run(object sender,EventArgs e) {
            if (busy) {
                if (download!=null) download.Cancel();
                action.Enabled=false;
                return;
            }
            string root=game.Text, zip=bundle.Text==Online ? null : bundle.Text;
            bool extra=reactions.Checked, undo=sender==restore;
            if(undo && MessageBox.Show(this,"Вернуть прежние файлы и настройки?","Откат русификатора",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            busy=true; fields.Enabled=action.Enabled=restore.Enabled=false;
            download=new CancellationTokenSource();
            if (!undo && zip==null) { action.Text="Отменить загрузку"; action.Enabled=true; }
            bar.Value=0;status.Text="Проверка сборки игры…";
            try {
                string result=await Task.Run(()=>undo ? Installer.Restore(root,Report) : Installer.Install(root,zip,extra,Report,download.Token));
                UpdateState();status.Text=result;bar.Value=100;
                MessageBox.Show(this,result,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(OperationCanceledException) {
                UpdateState();bar.Value=0;status.Text="Загрузка отменена. Нажмите основную кнопку ещё раз, чтобы продолжить.";
            } catch(Exception ex) {
                UpdateState();bar.Value=0;status.Text="Операция не завершена. Проверьте сообщение установщика.";
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {download.Dispose();download=null;busy=false;fields.Enabled=true;}
        }
    }
}
