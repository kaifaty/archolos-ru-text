using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Reflection;
[assembly: AssemblyTitle("Архолос • Русификатор 2.0.1")]
[assembly: AssemblyDescription("Русский текст, шрифт Train Studio и озвучка для «Архолоса» 2.0.")]
[assembly: AssemblyVersion("2.0.1.22")]

namespace ArcholosRu {
    sealed class Window : Form {
        readonly TextBox game = new TextBox(), bundle = new TextBox();
        readonly CheckBox reactions = new CheckBox(), dxvk = new CheckBox();
        readonly ComboBox textLanguage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        readonly ComboBox voiceLanguage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        bool lockedReactions;
        readonly ComboBox renderer=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        readonly Button graphics=new Button {UseVisualStyleBackColor=true};
        readonly Label graphicsHint=new Label();
        readonly Label gpu=new Label {AutoEllipsis=true};
        readonly ToolTip pluginTips=new ToolTip {AutoPopDelay=12000};
        readonly CheckBox[] plugins=Installer.Plugins.Select(p=>new CheckBox()).ToArray();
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
                if(restarted) {
                    Installer.CleanPrevious(args[1]);
                    window.Shown+=delegate {
                        if(window.game.TextLength>0 && Installer.Installed(window.game.Text))
                            window.EnsureShortcut();
                    };
                }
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
            const int languages=36, shift=56+languages;
            int extraHeight=26*((plugins.Length+1)/2)+25+48+shift;
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            AutoScroll=true;
            ClientSize=new Size(650,513+extraHeight);
            if(ClientSize.Height>Screen.FromControl(this).WorkingArea.Height-56) {
                AutoScrollMinSize=ClientSize;
                ClientSize=new Size(650+SystemInformation.VerticalScrollBarWidth,Screen.FromControl(this).WorkingArea.Height-56);
            }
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
            Row("Папка игры",game,0,delegate {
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
            var bold=new Font(Font,FontStyle.Bold);
            Note(fields,"Текст",0,137,55,26,bold,Ink);
            textLanguage.SetBounds(57,133,209,28); fields.Controls.Add(textLanguage);
            textLanguage.Items.Add("Русский");
            textLanguage.SelectedIndex=0;
            Note(fields,"Озвучка",282,137,80,26,bold,Ink);
            voiceLanguage.SetBounds(361,133,225,28); fields.Controls.Add(voiceLanguage);
            voiceLanguage.Items.AddRange(new[]{"Русская · студия и ИИ","Польская · оригинал"});
            voiceLanguage.SelectedIndex=0;
            textLanguage.SelectedIndexChanged+=delegate { UpdateStatus(); };
            voiceLanguage.SelectedIndexChanged+=delegate { UpdateStatus(); };
            reactions.Text="Установить также 274 синтетические реакции";
            reactions.Checked=true; reactions.SetBounds(0,134+languages,582,27); fields.Controls.Add(reactions);
            Note(fields,"Графика",0,168+languages,88,26,new Font(Font,FontStyle.Bold),Ink);
            renderer.Items.AddRange(Installer.RendererNames);
            renderer.SetBounds(91,163+languages,307,28); fields.Controls.Add(renderer);
            graphics.SetBounds(406,162+languages,180,31); fields.Controls.Add(graphics);
            graphics.Click+=Run;
            dxvk.Text="Режим совместимости для AMD (DXVK 2.7.1, нужен Vulkan 1.3)";
            graphicsHint.SetBounds(0,196+languages,580,24); fields.Controls.Add(graphicsHint);
            dxvk.SetBounds(0,193+languages,580,27); fields.Controls.Add(dxvk);
            gpu.SetBounds(0,220+languages,585,24); fields.Controls.Add(gpu);
            renderer.SelectedIndexChanged+=delegate { GraphicsState(); };
            dxvk.CheckedChanged+=delegate { GraphicsState(); };
            Shown+=async delegate {
                var text=await Task.Run(()=>Adapters());
                if(!IsDisposed) gpu.Text=text;
            };
            Note(fields,"Лимит FPS",0,195+shift,99,25,new Font(Font,FontStyle.Bold),Ink);
            var hint=new Label();
            hint.SetBounds(0,218+shift,585,23); fields.Controls.Add(hint);
            for (int i=0;i<limits.Length;i++) {
                limits[i].Location=new Point(108+i*92,193+shift);
                fields.Controls.Add(limits[i]);
            }
            limits[0].CheckedChanged+=delegate {
                hint.ForeColor=limits[0].Checked ? Ink : Color.FromArgb(153,54,18);
                hint.Text=limits[0].Checked ? "Разработчики рекомендуют играть при 60 FPS." :
                    "Выше 60 FPS возможны сбои физики, анимаций и подъёма на уступы.";
            };
            limits[0].Checked=true;
            Note(fields,"Плагины Union  ·  снимите флажок для удаления",0,242+shift,582,23,new Font(Font,FontStyle.Bold),Ink);
            for(int i=0;i<plugins.Length;i++) {
                plugins[i].SetBounds((i%2)*295,266+shift+(i/2)*26,290,25);
                fields.Controls.Add(plugins[i]);
            }
            Note(fields,"Можно выбрать папку игры без Steam и GOG. Старые архивы сохранятся для отката. Нужно до 2,56 ГБ, для графики ещё до 300 МБ.",0,203+extraHeight,582,51,Font,Ink);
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
        void EnsureShortcut() {
            try {
                Installer.CreateDesktopShortcut(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            } catch(Exception e) {
                MessageBox.Show(this,"Не удалось создать или обновить ярлык на рабочем столе.\n"+e.Message,
                                Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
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
            limits[0].Checked=true;
            lockedReactions=false;
            textLanguage.SelectedIndex=0;
            if(textLanguage.Items.Count>1) textLanguage.Items.RemoveAt(1);
            string language=Installer.BaseLanguage(game.Text);
            if(language!=null) textLanguage.Items.Add(language=="ENG" ? "Английский · игра" : "Польский · игра");
            textLanguage.Enabled=language!=null;
            voiceLanguage.SelectedIndex=0;
            reactions.Checked=true;
            UpdateState();
            string root=game.Text;
            if (root.Length==0) return;
            foreach (var limitButton in limits) limitButton.Enabled=false;
            action.Enabled=false;
            try {
                string limit="60";
                bool text=true,voice=true,extra=true;
                bool selected=await Task.Run(()=> {
                    Installer.Validate(root,false);
                    if (!Installer.Installed(root)) return false;
                    limit=Installer.FrameLimit(root);
                    Installer.ReadLanguages(root,out text,out voice,out extra);
                    return true;
                });
                if (selected && !IsDisposed && !busy && root==game.Text) {
                    lockedReactions=voice;
                    textLanguage.SelectedIndex=text || language==null ? 0 : 1;
                    voiceLanguage.SelectedIndex=voice ? 0 : 1;
                    reactions.Checked=!voice || extra;
                    UpdateStatus();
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
        static string Adapters() {
            try {
                using(var query=new System.Management.ManagementObjectSearcher("SELECT Name,PNPDeviceID FROM Win32_VideoController"))
                using(var list=query.Get()) {
                    var names=new System.Collections.Generic.List<string>();
                    bool amd=false;
                    foreach(System.Management.ManagementObject device in list) {
                        using(device) {
                            string id=Convert.ToString(device["PNPDeviceID"]);
                            if(!id.StartsWith("PCI",StringComparison.OrdinalIgnoreCase)) continue;
                            names.Add(Convert.ToString(device["Name"]));
                            amd|=id.IndexOf("VEN_1002",StringComparison.OrdinalIgnoreCase)>=0;
                        }
                    }
                    if(names.Count>0) return String.Join(" / ",names)+(amd ? "  ·  При вылетах DX11 попробуйте DXVK." : "");
                }
            } catch(Exception) { } // WMI can be unavailable. Selection remains manual.
            return "Видеокарта не определена. Выберите рендерер вручную.";
        }
        void GraphicsState() {
            bool enabled=game.TextLength>0 && renderer.SelectedIndex>=0;
            bool foreign=game.TextLength>0 && Installer.HasProxy(game.Text) && !Installer.OwnRenderer(game.Text);
            bool nightly=renderer.SelectedIndex>=Installer.Nightly11;
            bool canUseDxvk=enabled && renderer.SelectedIndex>0 && !nightly;
            dxvk.Visible=dxvk.Enabled=canUseDxvk;
            if(!canUseDxvk) dxvk.Checked=false;
            graphicsHint.Visible=!canUseDxvk;
            graphicsHint.Text=foreign ? "Обнаружен ddraw.dll. Можно выбрать DX11 или DX12 с резервной копией." :
                renderer.SelectedIndex==0 && Installer.HasExternalBackup(game.Text) ? "При отключении GD3D11 вернутся файлы прежнего рендерера." :
                renderer.SelectedIndex==Installer.Aces12 ? "Экспозиция 0,75. При смене профиля вернём прежние настройки света." :
                renderer.SelectedIndex==Installer.Nightly12 ? "DX12 включится автоматически. Если он недоступен, игра попробует DX11." :
                nightly ? "Тестовая сборка Kirides с DirectX 11. DXVK для неё недоступен." :
                "Выберите DX11 или DX12. Параметры запуска менять не нужно.";
            graphics.Text=renderer.SelectedIndex!=0 || foreign ? "Применить графику" :
                Installer.HasExternalBackup(game.Text) ? "Вернуть прежний" : "Убрать GD3D11";
            graphics.Enabled=enabled && (renderer.SelectedIndex!=Installer.CurrentRenderer(game.Text)
                || dxvk.Checked!=Installer.OwnDxvk(game.Text));
        }
        void UpdateState() {
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            bool managed=game.TextLength>0 && Installer.OwnRenderer(game.Text);
            bool proxy=game.TextLength>0 && Installer.HasProxy(game.Text);
            bool foreign=proxy && !managed;
            renderer.Enabled=game.TextLength>0;
            renderer.Items[0]=foreign ? "Оставить текущую графику" :
                managed && Installer.HasExternalBackup(game.Text) ? "Вернуть прежнюю графику" : Installer.RendererNames[0];
            renderer.SelectedIndex=managed ? Installer.CurrentRenderer(game.Text) : 0;
            dxvk.Checked=managed && Installer.OwnDxvk(game.Text);
            GraphicsState();
            bool withPlugins=false;
            for(int i=0;i<plugins.Length;i++) {
                var p=Installer.Plugins[i];
                bool own=game.TextLength>0 && Installer.OwnPlugin(game.Text,p);
                bool other=game.TextLength>0 && !own && Installer.OtherPlugin(game.Text,p);
                plugins[i].Enabled=game.TextLength>0 && !other;
                plugins[i].Checked=own || other;
                plugins[i].Text=other ? p.Label.Split('·')[0].Trim()+" (сторонний)" : p.Label;
                plugins[i].AccessibleDescription=p.Caption;
                pluginTips.SetToolTip(plugins[i],p.Caption+(other ? "\nУстановлен отдельно. Управление недоступно." : ""));
                withPlugins|=own;
            }
            restore.Visible=restore.Enabled=installed || managed || withPlugins;
            action.Width=restore.Enabled ? restore.Left-action.Left-12 : bar.Width;
            action.Enabled=game.TextLength>0 && bundle.TextLength>0;
            UpdateStatus();
        }
        void UpdateStatus() {
            bool dub=voiceLanguage.SelectedIndex==0, russian=textLanguage.SelectedIndex==0;
            reactions.Enabled=dub && !lockedReactions;
            reactions.Visible=dub;
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            action.Text=installed ? "Проверить и обновить" : russian ? "Установить русский язык" : "Применить настройки";
            status.Text=game.TextLength==0 ? "Нажмите «Обзор…» в строке «Папка игры» и выберите папку «Архолоса» с Data и System." :
                !dub ? "Оригинальные польские голоса. "+(installed ? "Установленная русская озвучка сохранится для переключения обратно." :
                    russian ? "Для русского текста и шрифтов нужно около 52 МБ." : "Архивы русификатора скачивать не нужно.") :
                installed ? "Закройте игру. Загрузятся только недостающие файлы. Настройки применятся при обновлении." :
                "Русская озвучка сочетает записи Train Studio и синтезированные реплики. Голоса персонажей могут меняться.";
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
            bool russianText=textLanguage.SelectedIndex==0, russianVoice=voiceLanguage.SelectedIndex==0;
            bool extra=russianVoice && reactions.Checked, undo=sender==restore;
            string fps=(string)limits.Single(option=>option.Checked).Tag;
            var selected=Installer.Plugins.Where((p,i)=>plugins[i].Enabled && plugins[i].Checked).ToArray();
            bool graphicsOnly=sender==graphics;
            int choice=renderer.SelectedIndex;
            bool useDxvk=dxvk.Checked;
            bool dx=graphics.Enabled;
            string prompt=Installer.OwnRenderer(root) ? "Удалить установленный программой GD3D11 и откатить русификатор?" : "Вернуть прежние файлы и настройки?";
            bool saved=Installer.HasExternalBackup(root);
            bool replaceExternal=!undo && dx && choice>0 && (saved || (Installer.HasProxy(root) && !Installer.OwnRenderer(root)));
            if(replaceExternal && MessageBox.Show(this,
                "Применить "+Installer.RendererNames[choice]+"?\n\n"+
                "Установщик сохранит прежний ddraw.dll и заменяемые файлы графики в "+Installer.ExternalZip+
                ". Другие моды, использующие эти файлы, могут перестать работать.\n\n"+
                "Для отката выберите «Вернуть прежнюю графику».",
                "Замена рендерера",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            if(undo && saved) prompt="Вернуть прежнюю графику и откатить русификатор?";
            if(undo && Installer.Plugins.Any(p=>Installer.OwnPlugin(root,p))) prompt+="\nУстановленные программой плагины Union также будут удалены.";
            if(undo && MessageBox.Show(this,prompt,"Откат русификатора",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            if(!undo && dx && choice==0 && MessageBox.Show(this,saved ? "Вернуть файлы прежнего рендерера из резервной копии?" : "Удалить GD3D11 и DXVK, установленные этой программой? Настройки графики сохранятся.",
                "Отключить рендерер",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            busy=true; release.Enabled=fields.Enabled=action.Enabled=restore.Enabled=false;
            download=new CancellationTokenSource();
            if (!undo && zip==null) { action.Text="Отменить загрузку"; action.Enabled=true; }
            bar.Value=0;status.Text="Проверка сборки игры…";
            try {
                string result=graphicsOnly ? "" : await Task.Run(()=>undo ? Installer.Restore(root,Report) : Installer.Install(root,zip,extra,Report,download.Token,fps,russianText,russianVoice));
                if (undo) {
                    limits[0].Checked=true;
                    lockedReactions=false;
                } else if(!graphicsOnly) {
                    lockedReactions=russianVoice;
                    if(!russianVoice) reactions.Checked=true;
                    EnsureShortcut();
                }
                if(!graphicsOnly && !undo && (selected.Length>0 || Installer.Plugins.Any(p=>Installer.OwnPlugin(root,p)))) {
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
                    action.Text="Отменить загрузку";
                    action.Enabled=true;
                    bar.Value=0;
                    string prefix=graphicsOnly ? "" : "Русификатор установлен. ";
                    try {
                        bool changed=await Task.Run(()=>Installer.ChangeRenderer(root,choice,useDxvk,Report,download.Token,replaceExternal));
                        result=prefix+(!changed ? "Графика не изменена." : choice==0 ? (saved ? "Прежняя графика восстановлена." : "Рендерер удалён.") :
                            "Выбрано — "+Installer.RendererNames[choice]+(useDxvk ? " с DXVK." : "."));
                    } catch(OperationCanceledException) {
                        result=prefix+"Загрузка графики отменена.";
                    } catch(Exception problem) {
                        throw new IOException(prefix+"Не удалось изменить графику.\n"+problem.Message,problem);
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
