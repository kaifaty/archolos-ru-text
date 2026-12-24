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
[assembly: AssemblyVersion("2.0.1.28")]

namespace ArcholosRu {
    sealed class Window : Form {
        readonly TextBox game = new TextBox(), bundle = new TextBox();
        readonly CheckBox reactions = new CheckBox(), dxvk = new CheckBox();
        readonly ComboBox textLanguage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        readonly ComboBox voiceLanguage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        readonly Button layout=new Button {UseVisualStyleBackColor=true};
        readonly Label fontState=new Label();
        readonly Button fontOnly=new Button {Text="Только шрифт…",UseVisualStyleBackColor=true};
        readonly ComboBox renderer=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        readonly ComboBox preset=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList};
        int recommended;
        readonly Button graphics=new Button {UseVisualStyleBackColor=true};
        readonly Label graphicsHint=new Label();
        readonly Label gpu=new Label {AutoEllipsis=true};
        readonly ToolTip pluginTips=new ToolTip {AutoPopDelay=12000};
        readonly CheckBox[] plugins=Installer.Plugins.Select(p=>new CheckBox()).ToArray();
        readonly CheckBox bodies=new CheckBox {Text="Сохранять тела с добычей",Enabled=false};
        readonly CheckBox mana=new CheckBox {Text="Всегда показывать полоску маны",Enabled=false};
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
            const int languages=36, shift=90+languages;
            const int manaHeight=26;
            int extraHeight=manaHeight+72+26*((plugins.Length+1)/2)+25+48+shift;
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
            voiceLanguage.Items.AddRange(new[]{"Русская · студия и ИИ","Польская · оригинал","Русская + польская"});
            voiceLanguage.SelectedIndex=0;
            textLanguage.SelectedIndexChanged+=delegate { UpdateStatus(); };
            voiceLanguage.SelectedIndexChanged+=delegate { UpdateStatus(); };
            reactions.Text="Синтетические крики, вздохи и другие реакции (274 записи)";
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
            Note(fields,"Профиль",0,248+languages,88,26,bold,Ink);
            preset.SetBounds(91,244+languages,495,28); fields.Controls.Add(preset);
            preset.Items.AddRange(Installer.Presets);
            preset.Items.Add("Автоматически · определение видеокарты…");
            preset.Items.Add("Вернуть настройки до профиля DX11");
            preset.SelectedIndex=0;
            preset.SelectedIndexChanged+=delegate { GraphicsState(); };
            renderer.SelectedIndexChanged+=delegate {
                preset.SelectedIndex=NewDx11() && recommended>0 ? 5 : 0;
                GraphicsState();
            };
            dxvk.CheckedChanged+=delegate { GraphicsState(); };
            Shown+=async delegate {
                var result=await Task.Run(()=>Adapters());
                if(IsDisposed) return;
                gpu.Text=result.Item1;
                recommended=result.Item2;
                preset.Items[5]=recommended==0 ? "Автоподбор недоступен · выберите профиль вручную" :
                    "Автоматически · "+Installer.Presets[recommended];
                if(NewDx11() && preset.SelectedIndex==0 && recommended>0) preset.SelectedIndex=5;
                GraphicsState();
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
            mana.SetBounds(0,242+shift,292,25);
            bodies.SetBounds(295,242+shift,290,25);
            fields.Controls.Add(bodies);
            pluginTips.SetToolTip(bodies,"Когда вы уходите далеко, тела с добычей остаются. Пустые тела могут исчезать. Сюжетные события могут убрать любые тела.");
            fields.Controls.Add(mana);
            pluginTips.SetToolTip(mana,"Доступно с русским текстом. Нажмите основную кнопку установки или обновления.");
            Note(fields,"Плагины Union  ·  снимите флажок для удаления",0,242+shift+manaHeight,582,23,new Font(Font,FontStyle.Bold),Ink);
            for(int i=0;i<plugins.Length;i++) {
                plugins[i].SetBounds((i%2)*295,266+shift+manaHeight+(i/2)*26,290,25);
                fields.Controls.Add(plugins[i]);
            }
            fontState.SetBounds(0,135+extraHeight,398,26); fields.Controls.Add(fontState);
            fontOnly.SetBounds(406,130+extraHeight,180,31); fields.Controls.Add(fontOnly);
            fontOnly.Click+=Run;
            layout.SetBounds(0,166+extraHeight,586,31); fields.Controls.Add(layout);
            layout.Click+=Run;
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
            mana.Enabled=mana.Checked=false;
            bodies.Enabled=bodies.Checked=false;
            limits[0].Checked=true;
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
                bool showMana=false;
                bool? keepBodies=null;
                bool text=true,extra=true;
                VoiceMode voice=VoiceMode.Russian;
                bool selected=await Task.Run(()=> {
                    Installer.Validate(root,false);
                    keepBodies=Installer.KeepBodies(root);
                    showMana=Installer.AlwaysMana(root);
                    if (!Installer.Installed(root)) return false;
                    limit=Installer.FrameLimit(root);
                    Installer.ReadLanguages(root,out text,out voice,out extra);
                    return true;
                });
                if(!IsDisposed && !busy && root==game.Text) {
                    bodies.Checked=keepBodies==true;
                    bodies.Enabled=keepBodies.HasValue;
                    mana.Checked=showMana;
                    mana.Enabled=textLanguage.SelectedIndex==0;
                }
                if (selected && !IsDisposed && !busy && root==game.Text) {
                    textLanguage.SelectedIndex=text || language==null ? 0 : 1;
                    voiceLanguage.SelectedIndex=(int)voice;
                    reactions.Checked=extra;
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
        static long MemoryMb(string name) {
            // Win32_VideoController.AdapterRAM truncates capacities above 4 GiB.
            try {
                using(var root=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) {
                    if(root==null) return 0;
                    foreach(string id in root.GetSubKeyNames().Where(x=>x.Length==4)) {
                        using(var key=root.OpenSubKey(id)) {
                            if(key!=null && String.Equals(name,key.GetValue("DriverDesc") as string,StringComparison.OrdinalIgnoreCase))
                                return Convert.ToInt64(key.GetValue("HardwareInformation.qwMemorySize"))/1048576;
                        }
                    }
                }
            } catch(Exception) { } // Use model and resolution when driver memory information is missing.
            return 0;
        }
        internal static Tuple<string,int> Adapters() {
            try {
                using(var query=new System.Management.ManagementObjectSearcher(
                    "SELECT Name,PNPDeviceID,CurrentHorizontalResolution,CurrentVerticalResolution FROM Win32_VideoController"))
                using(var list=query.Get()) {
                    Tuple<string,int> result=null;
                    foreach(System.Management.ManagementObject device in list) using(device) {
                        string id=Convert.ToString(device["PNPDeviceID"]);
                        if(!id.StartsWith("PCI",StringComparison.OrdinalIgnoreCase)) continue;
                        int w=Convert.ToInt32(device["CurrentHorizontalResolution"]),h=Convert.ToInt32(device["CurrentVerticalResolution"]);
                        if(w<=0 || h<=0) continue;
                        if(result!=null) return Tuple.Create("Несколько активных видеокарт · выберите профиль вручную.",0);
                        string name=Convert.ToString(device["Name"]);
                        long mb=MemoryMb(name);
                        string amd=id.IndexOf("VEN_1002",StringComparison.OrdinalIgnoreCase)>=0 ? " · При вылетах DX11 попробуйте DXVK." : "";
                        result=Tuple.Create(name+(mb>0 ? " · "+(mb/1024.0).ToString("0.#")+" ГБ" : "")+" · "+w+"×"+h+amd,
                            Installer.Recommend(name,mb,w,h));
                    }
                    if(result!=null) return result;
                }
            } catch(Exception) { } // WMI can be unavailable. Selection remains manual.
            return Tuple.Create("Видеокарта не определена · выберите профиль вручную.",0);
        }
        bool NewDx11() {
            return renderer.SelectedIndex>0 && renderer.SelectedIndex<=Installer.Nightly11 &&
                game.TextLength>0 && Installer.CurrentRenderer(game.Text)==0 && !Installer.HasProxy(game.Text);
        }
        int SelectedPreset() {
            if(renderer.SelectedIndex<=0 || renderer.SelectedIndex>Installer.Nightly11) return 0;
            return preset.SelectedIndex==5 ? recommended : preset.SelectedIndex==6 ? -1 : preset.SelectedIndex;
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
            preset.Enabled=enabled && renderer.SelectedIndex>=1 && renderer.SelectedIndex<=Installer.Nightly11;
            graphics.Enabled=enabled && (SelectedPreset()!=0 || renderer.SelectedIndex!=Installer.CurrentRenderer(game.Text)
                || dxvk.Checked!=Installer.OwnDxvk(game.Text));
        }
        void UpdateState() {
            fontOnly.Enabled=game.TextLength>0;
            fontState.Text="Шрифт · выберите папку игры";
            if(fontOnly.Enabled) {
                try { fontState.Text="Шрифт · "+Installer.FontStatus(game.Text); }
                catch(System.Exception) { fontState.Text="Шрифт · ошибка проверки"; }
            }
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            bool? wide=null;
            try { if(installed) wide=Installer.MenuLayout(game.Text); }
            catch(Exception) { layout.Enabled=false; }
            layout.Enabled=wide.HasValue;
            layout.Tag=wide==false;
            layout.Text=!wide.HasValue ? "Разметка меню · нужен установленный русский текст" :
                wide.Value ? "Вернуть прежнюю разметку и подписи" : "Применить новую разметку и короткие подписи";
            bool managed=game.TextLength>0 && Installer.OwnRenderer(game.Text);
            bool proxy=game.TextLength>0 && Installer.HasProxy(game.Text);
            bool foreign=proxy && !managed;
            renderer.Enabled=game.TextLength>0;
            renderer.Items[0]=foreign ? "Оставить текущую графику" :
                managed && Installer.HasExternalBackup(game.Text) ? "Вернуть прежнюю графику" : Installer.RendererNames[0];
            renderer.SelectedIndex=managed ? Installer.CurrentRenderer(game.Text) : 0;
            preset.Items[0]=managed ? Installer.PresetStatus(game.Text) : Installer.Presets[0];
            preset.SelectedIndex=0;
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
            var voice=(VoiceMode)voiceLanguage.SelectedIndex;
            bool russian=textLanguage.SelectedIndex==0;
            mana.Enabled=russian;
            reactions.Visible=voice==VoiceMode.Russian;
            bool installed=game.TextLength>0 && Installer.Installed(game.Text);
            action.Text=installed ? "Проверить и обновить" : russian ? "Установить русский язык" : "Применить настройки";
            status.Text=game.TextLength==0 ? "Нажмите «Обзор…» в строке «Папка игры» и выберите папку «Архолоса» с Data и System." :
                voice==VoiceMode.Hybrid ? "Записи Train Studio — на русском, остальные реплики и реакции — на польском. Без синтеза речи." :
                voice==VoiceMode.Polish ? "Оригинальные польские голоса. "+(installed ? "Установленная русская озвучка сохранится для переключения обратно." :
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
            bool russianText=textLanguage.SelectedIndex==0;
            var voice=(VoiceMode)voiceLanguage.SelectedIndex;
            bool extra=voice==VoiceMode.Russian && reactions.Checked, undo=sender==restore;
            bool? keepBodies=bodies.Enabled ? (bool?)bodies.Checked : null;
            bool? showMana=mana.Enabled ? (bool?)mana.Checked : null;
            string fps=(string)limits.Single(option=>option.Checked).Tag;
            var selected=Installer.Plugins.Where((p,i)=>plugins[i].Enabled && plugins[i].Checked).ToArray();
            bool? compact=null;
            if(sender==fontOnly) {
                var reply=MessageBox.Show(this,"Изменится только архив шрифтов Train Studio. Текст, озвучка и настройки останутся прежними.\n\nУменьшить крупный шрифт меню?\n«Да» — компактный (31 пиксель, по умолчанию).\n«Нет» — обычный (35 пикселей).",
                    "Только шрифт",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
                if(reply==DialogResult.Cancel) return;
                compact=reply==DialogResult.Yes;
            }
            bool graphicsOnly=sender==graphics;
            int choice=renderer.SelectedIndex, profile=SelectedPreset();
            bool useDxvk=dxvk.Checked;
            bool menuOnly=sender==layout;
            bool dx=!menuOnly && !compact.HasValue && graphics.Enabled;
            if(!undo && !compact.HasValue && !menuOnly && preset.Enabled) {
                if(preset.SelectedIndex==5 && recommended==0) {status.Text="Выберите профиль вручную."; return;}
                if(profile<0 && !Installer.HasPreset(root)) {status.Text="В этой папке нет резервной копии профиля DX11."; return;}
            }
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
            if (!menuOnly && !undo && zip==null) { action.Text="Отменить загрузку"; action.Enabled=true; }
            bar.Value=0;status.Text="Проверка сборки игры…";
            try {
                if(menuOnly) {
                    bool wide=(bool)layout.Tag;
                    await Task.Run(()=>Installer.ChangeMenu(root,wide,Report));
                    UpdateState(); bar.Value=100;
                    status.Text=wide ? "Новая разметка и короткие подписи включены." : "Прежняя разметка и подписи восстановлены.";
                    return;
                }
                if(compact.HasValue) {
                    var message=await Task.Run(()=>Installer.Install(root,zip,false,Report,download.Token,fontOnlyCompact:compact));
                    UpdateState(); status.Text=message; bar.Value=100;
                    return;
                }
                string result=graphicsOnly ? "" : await Task.Run(()=>undo ? Installer.Restore(root,Report) : Installer.Install(root,zip,extra,Report,download.Token,fps,russianText,voice,alwaysMana:showMana,keepBodies:keepBodies));
                if (undo) {
                    limits[0].Checked=true;
                    mana.Checked=false;
                    bodies.Checked=Installer.KeepBodies(root)==true;
                }
                else if(!graphicsOnly) EnsureShortcut();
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
                        bool changed=await Task.Run(()=>Installer.ChangeRenderer(root,choice,useDxvk,Report,download.Token,replaceExternal,profile));
                        result=prefix+(!changed ? "Графика не изменена." : choice==0 ? (saved ? "Прежняя графика восстановлена." : "Рендерер удалён.") :
                            "Выбрано — "+Installer.RendererNames[choice]+(profile>0 ? " · "+Installer.Presets[profile] : profile<0 ? " · настройки восстановлены" : "")+(useDxvk ? " с DXVK." : "."));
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
