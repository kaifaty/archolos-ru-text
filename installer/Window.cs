using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Reflection;
[assembly: AssemblyTitle("Архолос • Русификатор 2.0.1")]
[assembly: AssemblyDescription("Русский текст, шрифт Train Studio и озвучка для «Архолоса» 2.0 в Steam.")]
[assembly: AssemblyVersion("2.0.1.14")]

namespace ArcholosRu {
    sealed class Window : Form {
        readonly TextBox game = new TextBox(), bundle = new TextBox();
        readonly CheckBox reactions = new CheckBox(), renderer = new CheckBox();
        readonly CheckBox[] plugins=Installer.Plugins.Select(p=>new CheckBox {Text=p.Caption}).ToArray();
        readonly RadioButton[] limits=Installer.FrameLimits.Select(f=>new RadioButton {
            Text=f=="0" ? "Без ограничений" : f, Tag=f, AutoSize=true
        }).ToArray();
        readonly ProgressBar bar = new ProgressBar();
        readonly Label status = new Label();
        readonly Button action = new Button(), restore = new Button();
        readonly LinkLabel release = new LinkLabel();
        readonly Panel fields = new Panel();
        bool busy;
        Installer.SetupAsset update;
        CancellationTokenSource download;
        const string Online="GitHub Releases  ·  скачать автоматически";
        static readonly Color Ink=Color.FromArgb(43,38,33), Brass=Color.FromArgb(110,69,20);
        [STAThread]
        static void Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var window=new Window();
            bool restarted=Installer.AcknowledgeUpdate(args);
            using(var gate=new Mutex(false,@"Local\ArcholosRU27583160A")) {
                try { if (!gate.WaitOne(restarted ? 20000 : 0)) { MessageBox.Show("Установщик уже открыт."); return; } }
                catch(AbandonedMutexException) { }
                if(restarted) Installer.CleanPrevious(args[1]);
                try { Application.Run(window); }
                finally { gate.ReleaseMutex(); }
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
            Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Segoe UI",10F);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            int extraHeight=26*plugins.Length+25+48;
            ClientSize=new Size(650,513+extraHeight);
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            BackColor=Color.FromArgb(248,246,241); ForeColor=Ink;
            var head=new Panel {BackColor=Ink}; head.SetBounds(0,0,650,94); Controls.Add(head);
            Note(head,"Версия " + Assembly.GetExecutingAssembly().GetName().Version,488,26,145,26,Font,Color.WhiteSmoke);
            var crest=new PictureBox { Image=Icon.ToBitmap(), SizeMode=PictureBoxSizeMode.Zoom };
            crest.SetBounds(30,14,34,34); head.Controls.Add(crest);
            Note(head,"Архолос  /  Русский язык",72,13,407,43,new Font("Georgia",20,FontStyle.Bold),Color.FromArgb(247,220,166));
            release.SetBounds(30,58,598,26);
            release.LinkColor=Color.WhiteSmoke; release.ActiveLinkColor=Color.Gold;
            release.Text="Проверяю обновления установщика на GitHub…";
            release.LinkClicked+=async delegate {
                if(busy) return;
                if(update!=null) { await UpdateInstaller(); return; }
                try { System.Diagnostics.Process.Start(Installer.Latest); }
                catch(Exception) { MessageBox.Show(this,"Откройте в браузере " + Installer.Latest); }
            };
            head.Controls.Add(release);
            fields.SetBounds(32,103,589,254+extraHeight); Controls.Add(fields);
            Row("Папка игры в Steam",game,0,delegate {
                using(var dlg=new FolderBrowserDialog {Description="Выберите папку Архолоса с Data и System", ShowNewFolderButton=false}) {
                    if(dlg.ShowDialog(this)==DialogResult.OK) { game.Text=dlg.SelectedPath; SelectGame(); }
                }
            });
            Row("Источник перевода и озвучки",bundle,67,delegate(object sender,EventArgs e) {
                var button=(Button)sender;
                if(bundle.Text!=Online) {
                    bundle.Text=Online;button.Text="Обзор…";UpdateStatus();return;
                }
                using(var dlg=new OpenFileDialog {Filter="Архив ZIP|*.zip",Title="Выберите "+Installer.Bundle}) {
                    try { dlg.FileName=Installer.FindBundle(); } catch(IOException) { }
                    if(dlg.ShowDialog(this)==DialogResult.OK) { bundle.Text=dlg.FileName; button.Text="Из сети"; UpdateStatus(); }
                }
            });
            reactions.Text="Установить также 274 синтетические реакции";
            reactions.Checked=true; reactions.SetBounds(0,134,582,27); fields.Controls.Add(reactions);
            renderer.SetBounds(0,164,582,27); fields.Controls.Add(renderer);
            Note(fields,"Лимит FPS",0,195,99,25,new Font(Font,FontStyle.Bold),Ink);
            var hint=new Label();
            hint.SetBounds(0,218,585,23); fields.Controls.Add(hint);
            for (int i=0;i<limits.Length;i++) {
                limits[i].Location=new Point(108+i*92,193);
                fields.Controls.Add(limits[i]);
            }
            limits[0].CheckedChanged+=delegate {
                hint.ForeColor=limits[0].Checked ? Ink : Color.FromArgb(153,54,18);
                hint.Text=limits[0].Checked ? "Разработчики рекомендуют играть при 60 FPS." :
                    "Выше 60 FPS возможны сбои физики, анимаций и подъёма на уступы.";
            };
            limits[0].Checked=true;
            Note(fields,"Плагины Union  ·  снимите флажок для удаления",0,242,582,23,new Font(Font,FontStyle.Bold),Ink);
            for(int i=0;i<plugins.Length;i++) {
                plugins[i].SetBounds(0,266+i*26,585,25);
                fields.Controls.Add(plugins[i]);
            }
            Note(fields,"Менять язык в Steam не нужно. Старые русские архивы 1.2.11 сохранятся для отката. Нужно до 2,56 ГБ, для DX11 ещё 60 МБ.",0,203+extraHeight,582,51,Font,Ink);
            bar.SetBounds(32,362+extraHeight,586,8); Controls.Add(bar);
            status.SetBounds(30,380+extraHeight,589,57); status.UseMnemonic=false; Controls.Add(status);
            action.SetBounds(32,448+extraHeight,586,47); action.Font=new Font(Font,FontStyle.Bold);
            action.BackColor=Brass; action.ForeColor=Color.White; action.FlatStyle=FlatStyle.Flat;
            action.FlatAppearance.BorderSize=0; action.Click+=Run; Controls.Add(action);
            restore.SetBounds(418,448+extraHeight,200,47); restore.Text="Откатить установку";
            restore.UseVisualStyleBackColor=true; restore.Click+=Run; Controls.Add(restore);
            FormClosing+=delegate(object sender,FormClosingEventArgs e) { e.Cancel=busy; };
            Shown+=async delegate {
                try { game.Text=Installer.FindGame(); } catch(Exception) { game.Text=""; }
                bundle.Text=Online;
                SelectGame();
                try {
                    update=await Task.Run(()=>Installer.CheckRelease());
                    if (IsDisposed) return;
                    if(update==null) {
                        release.Text="Установщик актуален  ·  Открыть выпуск на GitHub";
                        return;
                    }
                    release.Text="Доступна новая версия  ·  Обновить установщик и перезапустить";
                    release.LinkColor=Color.Gold;
                    if(!busy && Enabled && MessageBox.Show(this,
                        "Доступен новый установщик. Скачать его с GitHub и перезапустить программу?\nФайлы игры останутся без изменений.",
                        "Обновить установщик сейчас?",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                        await UpdateInstaller();
                } catch(Exception) {
                    if (!IsDisposed) release.Text="Проверка обновлений недоступна  ·  Открыть GitHub";
                }
            };
        }
        async Task UpdateInstaller() {
            if(busy || update==null) return;
            busy=true;
            bool canRun=action.Enabled,canRestore=restore.Enabled;
            string caption=action.Text;
            fields.Enabled=restore.Enabled=release.Enabled=false;
            download=new CancellationTokenSource();
            action.Text="Отменить обновление";
            action.Enabled=true;
            status.Text="Скачиваю и проверяю новый установщик с GitHub…";
            bar.Value=0;bar.Style=ProgressBarStyle.Marquee;
            bool restart=false;
            try {
                await Task.Run(()=>Installer.UpdateSetup(update,download.Token));
                restart=true;
            } catch(OperationCanceledException) {
                status.Text="Обновление установщика отменено.";
            } catch(Exception e) {
                status.Text="Не удалось обновить установщик. Можно продолжить работу или повторить попытку.";
                MessageBox.Show(this,e.Message+"\nПроверьте доступ на запись в папку установщика или скачайте EXE вручную.\n"+Installer.Latest,
                    "Обновление установщика",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {
                download.Dispose();download=null;busy=false;
                fields.Enabled=release.Enabled=true;
                action.Enabled=canRun;restore.Enabled=canRestore;action.Text=caption;
                bar.Style=ProgressBarStyle.Continuous;
            }
            if(restart) Close();
        }
        async void SelectGame() {
            renderer.Checked=false;
            limits[0].Checked=true;
            UpdateState();
            string root=game.Text;
            if (root.Length==0) return;
            foreach (var limitButton in limits) limitButton.Enabled=false;
            action.Enabled=false;
            try {
                string limit="60";
                bool? selected=await Task.Run(()=> {
                    Installer.Validate(root,false);
                    if (!Installer.Installed(root)) return (bool?)null;
                    limit=Installer.FrameLimit(root);
                    return (bool?)Installer.UsesReactions(root);
                });
                if (selected.HasValue && !IsDisposed && !busy && root==game.Text) {
                    reactions.Checked=selected.Value;
                    limits[Array.IndexOf(Installer.FrameLimits,limit)].Checked=true;
                }
            }
            catch(Exception e) {
                if (!IsDisposed && !busy && root==game.Text) status.Text=e.Message;
            } finally {
                if (!IsDisposed && root==game.Text) {
                    foreach (var limitButton in limits) limitButton.Enabled=true;
                    if (!busy) action.Enabled=bundle.TextLength>0;
                }
            }
        }
        void UpdateState() {
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            reactions.Enabled=!installed;
            if (installed) reactions.Checked=File.Exists(Path.Combine(game.Text,"Data",Installer.Reactions));
            bool managed=game.TextLength>0 && Installer.OwnRenderer(game.Text);
            bool proxy=game.TextLength>0 && Installer.HasProxy(game.Text);
            renderer.Enabled=game.TextLength>0 && !proxy && !managed;
            renderer.Text=managed ? (proxy ? "DirectX 11 установлен программой. Откат также удалит GD3D11." :
                "Файлы DX11 неполны. Выполните откат перед повторной установкой.") :
                proxy ? "DX11 пропущен. В папке System уже есть ddraw.dll." :
                "Скачать и установить рендерер DirectX 11 (GD3D11 SK9, 12,8 МБ с GitHub)";
            if (!renderer.Enabled) renderer.Checked=managed && proxy;
            bool withPlugins=false;
            for(int i=0;i<plugins.Length;i++) {
                var p=Installer.Plugins[i];
                bool own=game.TextLength>0 && Installer.OwnPlugin(game.Text,p);
                bool other=game.TextLength>0 && !own && Installer.OtherPlugin(game.Text,p);
                plugins[i].Enabled=game.TextLength>0 && !other;
                plugins[i].Checked=own || other;
                plugins[i].Text=other ? p.Name+"  ·  установлен отдельно" : p.Caption;
                withPlugins|=own;
            }
            restore.Visible=restore.Enabled=installed || managed || withPlugins;
            action.Width=restore.Enabled ? restore.Left-action.Left-12 : bar.Width;
            action.Text=installed ? "Проверить и обновить" : "Установить русский язык";
            action.Enabled=game.TextLength>0 && bundle.TextLength>0;
            UpdateStatus();
        }
        void UpdateStatus() {
            status.Text=game.TextLength>0 && Installer.Installed(game.Text) ? "Закройте игру. Загрузятся только изменившиеся или недостающие файлы. Выбранный лимит FPS применится при обновлении." :
                game.TextLength==0 ? "Укажите папку Архолоса в библиотеке Steam." :
                bundle.Text==Online ? "Закройте игру. Текст, шрифты и озвучка загрузятся с GitHub. Через «Обзор…» можно выбрать локальный ZIP." :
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
            string fps=(string)limits.Single(option=>option.Checked).Tag;
            var selected=Installer.Plugins.Where((p,i)=>plugins[i].Enabled && plugins[i].Checked).ToArray();
            bool dx=renderer.Enabled && renderer.Checked;
            string prompt=Installer.OwnRenderer(root) ? "Удалить установленный программой GD3D11 и откатить русификатор?" : "Вернуть прежние файлы и настройки?";
            if(undo && Installer.Plugins.Any(p=>Installer.OwnPlugin(root,p))) prompt+="\nУстановленные программой плагины Union также будут удалены.";
            if(undo && MessageBox.Show(this,prompt,"Откат русификатора",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            busy=true; release.Enabled=fields.Enabled=action.Enabled=restore.Enabled=false;
            download=new CancellationTokenSource();
            if (!undo && zip==null) { action.Text="Отменить загрузку"; action.Enabled=true; }
            bar.Value=0;status.Text="Проверка сборки игры…";
            try {
                string result=await Task.Run(()=>undo ? Installer.Restore(root,Report) : Installer.Install(root,zip,extra,Report,download.Token,fps));
                if (undo) limits[0].Checked=true;
                if(!undo && (selected.Length>0 || Installer.Plugins.Any(p=>Installer.OwnPlugin(root,p)))) {
                    action.Text="Отменить загрузку плагинов";
                    action.Enabled=true;
                    try {
                        bool changed=await Task.Run(()=>Installer.ChangePlugins(root,selected,Report,download.Token));
                        if(changed) result="Русификатор установлен. Выбор плагинов Union применён.";
                    } catch(OperationCanceledException) {
                        result="Русификатор установлен. Загрузка плагинов отменена.";
                        dx=false;
                    } catch(Exception problem) {
                        throw new IOException("Русификатор установлен. Проверьте плагины Union.\n"+problem.Message,problem);
                    }
                }
                if(!undo && dx) {
                    action.Text="Отменить загрузку DX11";
                    action.Enabled=true;
                    bar.Value=0;
                    try {
                        bool added=await Task.Run(()=>Installer.InstallRenderer(root,Report,download.Token));
                        result=added ? "Русификатор и GD3D11 SK9 установлены. Запускайте игру через Steam." :
                            "Русификатор установлен. Обнаружен существующий рендерер. DX11 пропущен.";
                    } catch(OperationCanceledException) {
                        result="Русификатор установлен. Загрузка DX11 отменена.";
                    } catch(Exception problem) {
                        throw new IOException("Русификатор установлен. Не удалось установить DX11.\n"+problem.Message,problem);
                    }
                }
                UpdateState();status.Text=result;bar.Value=100;
                MessageBox.Show(this,result,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(OperationCanceledException) {
                UpdateState();bar.Value=0;status.Text="Загрузка отменена. Нажмите основную кнопку ещё раз, чтобы продолжить.";
            } catch(Exception ex) {
                UpdateState();bar.Value=0;status.Text="Операция не завершена. Проверьте сообщение установщика.";
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {download.Dispose();download=null;busy=false;release.Enabled=fields.Enabled=true;}
        }
    }
}
