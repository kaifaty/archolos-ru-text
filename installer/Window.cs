using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Reflection;
[assembly: AssemblyTitle("Архолос • Русификатор 2.0.1")]
[assembly: AssemblyDescription("Русский текст, шрифт A и озвучка. Steam 27583160.")]
[assembly: AssemblyVersion("2.0.1.4")]

namespace ArcholosRu {
    sealed class Window : Form {
        readonly TextBox game = new TextBox(), bundle = new TextBox();
        readonly CheckBox reactions = new CheckBox();
        readonly ProgressBar bar = new ProgressBar();
        readonly Label status = new Label();
        readonly Button action = new Button();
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
            Text="Архолос  •  Русификатор";
            StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Segoe UI",10F);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(650,509);
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            BackColor=Color.FromArgb(248,246,241); ForeColor=Ink;
            var head=new Panel {BackColor=Ink}; head.SetBounds(0,0,650,94); Controls.Add(head);
            Note(head,"Архолос  /  Русский язык",28,13,585,43,new Font("Georgia",20,FontStyle.Bold),Color.FromArgb(247,220,166));
            Note(head,"Steam   ·   сборка 27583160   ·   шрифт A   ·   до 2,56 ГБ на диске игры",30,58,600,26,Font,Color.WhiteSmoke);
            fields.SetBounds(32,112,589,222); Controls.Add(fields);
            Row("Папка игры в Steam",game,0,delegate {
                using(var dlg=new FolderBrowserDialog {Description="Выберите папку Архолоса с Data и System", ShowNewFolderButton=false}) {
                    if(dlg.ShowDialog(this)==DialogResult.OK) { game.Text=dlg.SelectedPath; UpdateState(); }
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
            Note(fields,"Русские меню, диалоги, субтитры и речь. Если звук игры или речь выключены, установщик включит их. Сохранения останутся на месте.",0,171,582,51,Font,Ink);
            bar.SetBounds(32,342,586,8); Controls.Add(bar);
            status.SetBounds(30,365,589,57); status.UseMnemonic=false; Controls.Add(status);
            action.SetBounds(32,435,586,47); action.Font=new Font(Font,FontStyle.Bold);
            action.BackColor=Brass; action.ForeColor=Color.White; action.FlatStyle=FlatStyle.Flat;
            action.FlatAppearance.BorderSize=0; action.Click+=Run; Controls.Add(action);
            FormClosing+=delegate(object sender,FormClosingEventArgs e) { e.Cancel=busy; };
            Shown+=delegate {
                try { game.Text=Installer.FindGame(); } catch(Exception) { game.Text=""; }
                bundle.Text=Online;
                UpdateState();
            };
        }
        void UpdateState() {
            bool undo=game.TextLength>0 && Installer.Installed(game.Text);
            reactions.Enabled=!undo;
            action.Text=undo ? "Откатить установку" : "Установить русский язык";
            action.Enabled=game.TextLength>0 && (undo || bundle.TextLength>0);
            status.Text=undo ? "Найдена резервная копия. Можно вернуть файлы и настройки, изменённые установщиком." :
                game.TextLength==0 ? "Укажите папку Архолоса в библиотеке Steam." :
                bundle.Text==Online ? "Закройте игру. Загрузка из GitHub и с сайта автора Gothic HR начнётся после нажатия кнопки. Через «Обзор…» можно выбрать локальный ZIP." :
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
            bool extra=reactions.Checked, undo=Installer.Installed(root);
            if(undo && MessageBox.Show(this,"Вернуть прежние файлы и настройки?","Откат русификатора",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            busy=true; fields.Enabled=action.Enabled=false;
            download=new CancellationTokenSource();
            if (!undo && zip==null) { action.Text="Отменить загрузку"; action.Enabled=true; }
            bar.Value=0;status.Text="Проверка сборки игры…";
            try {
                string result=await Task.Run(()=>undo ? Installer.Restore(root,Report) : Installer.Install(root,zip,extra,Report,download.Token));
                UpdateState();status.Text=result;bar.Value=100;
                MessageBox.Show(this,result,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(OperationCanceledException) {
                UpdateState();bar.Value=0;status.Text="Загрузка отменена. Для продолжения нажмите «Установить русский язык».";
            } catch(Exception ex) {
                UpdateState();bar.Value=0;status.Text="Операция не завершена. Проверьте сообщение установщика.";
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {download.Dispose();download=null;busy=false;fields.Enabled=true;}
        }
    }
}
