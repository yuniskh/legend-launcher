using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("Legends Launcher")]
[assembly: AssemblyCompany("yuniskh")]
[assembly: AssemblyProduct("Legend Launcher")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace Legend {
    public sealed class Shell {
        static readonly Assembly Assembly = typeof(Shell).Assembly;
        readonly Window window;
        readonly string store;
        Library library;
        Entry current, edit;
        readonly List<ComboBox> inputs=new List<ComboBox>();
        readonly List<string> values=new List<string>();
        readonly Dictionary<string,Process> sessions=new Dictionary<string,Process>();
        bool fresh, dirty, checking;
        public Window View { get { return window; } }
        T Get<T>(string name) where T:class { return (T)window.FindName(name); }
        Button Btn(string name) { return Get<Button>(name); }
        TextBox Box(string name) { return Get<TextBox>(name); }
        TextBlock Text(string name) { return Get<TextBlock>(name); }
        static SolidColorBrush ColorOf(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        static Visibility Show(bool yes) { return yes ? Visibility.Visible : Visibility.Collapsed; }
        static T Resource<T>(string id) {
            using(var file=Assembly.GetManifestResourceStream(id)) return (T)XamlReader.Load(file);
        }
        public Shell(string path) {
            store=path;
            library=Storage.Load(path);
            window=Resource<Window>("Window.xaml");
            var canvas=Resource<Canvas>("Vista.xaml");
            canvas.Measure(new Size(canvas.Width,canvas.Height));
            canvas.Arrange(new Rect(0,0,canvas.Width,canvas.Height));
            Get<Border>("Picture").Background=new VisualBrush(canvas){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right};
            Text("Version").Text="v"+Assembly.GetName().Version.ToString(3);
            window.MaxHeight=Math.Max(window.MinHeight,SystemParameters.WorkArea.Height);
            window.MaxWidth=Math.Max(window.MinWidth,SystemParameters.WorkArea.Width);
            window.SizeChanged+=delegate{Text("Heading").MaxWidth=Math.Max(250,Get<Grid>("Hero").ActualWidth*.62);};
            Btn("Add").Click+=delegate{Edit(true);};
            Btn("Start").Click+=delegate{if(current==null) Edit(true); else Run(true);};
            Btn("Check").Click+=delegate{Run(false);};
            Btn("Save").Click+=delegate{Apply();};
            Btn("Cancel").Click+=delegate{Modal(false);};
            Btn("Edit").Click+=delegate{Edit(false);};
            Btn("Confirm").Click+=delegate{Commit();};
            Btn("Browse").Click+=delegate{Browse();};
            Btn("Link").Click+=delegate{Link();};
            Btn("Unlink").Click+=delegate{edit.Options.Clear();ShowLink();};
            Btn("Remove").Click+=delegate{Remove();};
            Btn("Folder").Click+=delegate {
                try {
                    string folder=current.Folder;
                    Storage.Local(folder);
                    if(!Directory.Exists(folder)) throw new IOException("Working folder not found.");
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+folder+"\""){UseShellExecute=false});
                } catch(Exception e) { Notice(e.Message,true); }
            };
            Btn("Pin").Click+=delegate {
                if(current==null || !Discard())return;
                string id=library.Favorite;
                library.Favorite=current.Id;
                if(!Persist()){library.Favorite=id;return;}
                Render(current);
                Notice("Default set. Legend will select this profile when you open it.",false);
            };
            window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape && Get<Grid>("Overlay").Visibility==Visibility.Visible){Modal(false);e.Handled=true;}
            };
            window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if (checking || !Discard()) e.Cancel=true;
            };
            Render(library.Initial());
        }
        void Notice(string msg,bool error) {
            var line=Text("Status");
            line.Text=msg;
            line.ToolTip=msg;
            line.Foreground=ColorOf(error?"#FFB09D":"#B3BDCE");
        }
        bool Ask(string message) {
            return MessageBox.Show(window,message,"Legend",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        bool Discard() {return !dirty || Ask("Discard unapplied changes to these settings?");}
        bool Persist() {
            try { Storage.Save(store,library); return true; }
            catch(Exception e) {MessageBox.Show(window,e.Message,"Cannot save profiles"); return false;}
        }
        static TextBlock Label(string s,string color,double size) {
            return new TextBlock {Text=s,FontSize=size,Foreground=ColorOf(color),TextTrimming=TextTrimming.CharacterEllipsis};
        }
        void Nav() {
            var list=Get<StackPanel>("Titles");
            list.Children.Clear();
            Text("Count").Text=library.Items.Count.ToString("D2");
            int n=0;
            foreach (var x in library.Items) {
                bool active=x==current;
                var dock=new DockPanel();
                string index=(++n).ToString("D2");
                var mark=Label(x.Id==library.Favorite ? "★" : index,active?"#81F4D4":"#8B92AC",12);
                mark.Width=31;
                mark.FontWeight=FontWeights.SemiBold;
                dock.Children.Add(mark);
                dock.Children.Add(Label(x.Name,active?"#D8FFF5":"#CFD3E2",14));
                var item=new Button {Content=dock,HorizontalContentAlignment=HorizontalAlignment.Stretch,Height=50,Padding=new Thickness(12,0,8,0),
                    Background=ColorOf(active?"#193537":"#00111525"),BorderBrush=ColorOf(active?"#295451":"#00111525"),
                    ToolTip=x.Name,Margin=new Thickness(0,0,0,5)};
                item.Click+=delegate{if(!checking && Discard()) Render(x);};
                list.Children.Add(item);
            }
        }
        void Info(string title,string body) {
            var panel=Get<StackPanel>("Details");
            var name=Label(title,"#9DA7C2",12);
            name.FontWeight=FontWeights.SemiBold;
            panel.Children.Add(name);
            var text=Label(body,"#E1E6F4",14);
            text.ToolTip=body;
            text.Margin=new Thickness(0,5,0,17);text.TextWrapping=TextWrapping.Wrap;
            panel.Children.Add(text);
        }
        bool InUse(Entry x) {
            if(x==null)return false;
            return library.Items.Any(other=>sessions.ContainsKey(other.Id) &&
                (other.Id==x.Id || x.Options.Select(o=>o.FileName).Intersect(other.Options.Select(o=>o.FileName),StringComparer.OrdinalIgnoreCase).Any()));
        }
        void Render(Entry x) {
            current=x;
            dirty=false;
            Btn("Check").IsEnabled=true;
            Nav();
            bool exists=x!=null;
            bool running=exists && sessions.ContainsKey(x.Id);
            bool locked=InUse(x);
            bool favorite=exists && library.Favorite==x.Id;
            bool options=exists && x.Options.Count>0;
            Get<StackPanel>("Toolbar").Visibility=Show(exists);
            Btn("Check").Visibility=Btn("Folder").Visibility=Show(exists);
            Btn("Start").Content=!exists?"＋   Add program":running?"Running":"▶    Launch";
            Btn("Start").IsEnabled=!locked;
            Btn("Edit").IsEnabled=!running;
            Get<StackPanel>("Details").IsEnabled=true;
            Btn("Pin").Content=favorite?"★   Default":"☆   Set default";
            Btn("Pin").IsEnabled=!favorite;
            Btn("Save").Visibility=Show(options);
            Btn("Save").IsEnabled=false;
            Text("Heading").Text=exists?x.Name:"Your library";
            Text("Heading").ToolTip=Text("Heading").Text;
            Text("Kicker").Text=exists?(x.Subtitle??"Local profile").ToUpperInvariant():"LEGEND   /   GET STARTED";
            Text("PanelTitle").Text=options?"Profile settings":exists?"Launch details":"Make it yours";
            Get<StackPanel>("Details").Children.Clear();
            inputs.Clear(); values.Clear();
            if(!exists) {
                Info("01     Choose your first program","Pick a trusted Windows application already on your PC.");
                Info("02     Set up a profile","Give it a name, choose a working folder and add optional launch arguments.");
                Info("03     Launch on your terms","Check files or launch when ready. You can keep multiple profiles for the same app.");
                Notice("Your library stays on this PC.",false);
                return;
            }
            try {
                if(options) {
                    var grid=new UniformGrid {Columns=3,Margin=new Thickness(0,0,-14,0)};
                    Get<StackPanel>("Details").Children.Add(grid);
                    foreach(var opt in x.Options) {
                        string value=opt.Read();
                        var field=new StackPanel {Margin=new Thickness(0,0,14,12)};
                        var label=Label(opt.Label,"#BBC2D7",12);
                        label.ToolTip=opt.Label;
                        label.Margin=new Thickness(0,0,0,6);
                        field.Children.Add(label);
                        var combo=new ComboBox { Height=36, IsEnabled=!locked, FontSize=13 };
                        System.Windows.Automation.AutomationProperties.SetName(combo,opt.Label);
                        for(int i=0;i<opt.Values.Length;i++)combo.Items.Add(opt.Labels.Length==opt.Values.Length?opt.Labels[i]:opt.Values[i]);
                        combo.SelectedIndex=Array.IndexOf(opt.Values,value);
                        if(combo.SelectedIndex<0)throw new InvalidDataException("Unsupported value. Review " + opt.Label + " or relink your INI.");
                        inputs.Add(combo); values.Add(value);
                        combo.SelectionChanged+=delegate{Changed();};
                        field.Children.Add(combo);
                        grid.Children.Add(field);
                    }
                } else if(x.Fixed) {
                    Info("Launch behavior",x.Confirmation);
                    Info("Profile","This connection is configured locally. Check the installation before launch.");
                } else {
                    Info("Program",x.Program);
                    Info("Start in",x.Folder);
                    Info("Launch arguments",String.IsNullOrWhiteSpace(x.Arguments)?"None":x.Arguments);
                    Info("Window",x.Minimize?"Minimize Legend after launch":"Keep Legend open");
                }
                x.CheckPaths();
                Notice(locked?"Close the active session before changing shared settings.":options?"Changes apply only when you save.":"Check files to verify the program and working folder.",false);
            } catch(Exception e) {
                Btn("Start").IsEnabled=false;
                Get<StackPanel>("Details").IsEnabled=false;
                Notice(e.Message,true);
                return;
            }
            Get<StackPanel>("Details").IsEnabled=true;
        }
        string[] Selected() {
            return inputs.Select((c,i)=>c.SelectedIndex>=0 && c.SelectedIndex<current.Options[i].Values.Length
                ?current.Options[i].Values[c.SelectedIndex]:values[i]).ToArray();
        }
        void Changed() {
            dirty=!Selected().SequenceEqual(values);
            Btn("Save").IsEnabled=dirty;
            Btn("Start").IsEnabled=Btn("Check").IsEnabled=!dirty;
            Notice(dirty?"Apply your changes before launching.":"Using the saved settings.",false);
        }
        void Apply() {
            try {
                if(!dirty)return;
                if(InUse(current))throw new IOException("Another active profile is using these settings.");
                string targets=String.Join(Environment.NewLine,current.Options.Where((o,i)=>Selected()[i]!=values[i]).Select(o=>o.FileName).Distinct());
                if(!Ask("Save settings for "+current.Name+"? Legend will back up the following files before updating them.\n\n"+targets))return;
                Storage.Apply(current,values.ToArray(),Selected());
                Render(current);
                Notice("Settings saved. Previous values are backed up beside the original files.",false);
            } catch(Exception e) {Notice(e.Message,true);}
        }
        void Modal(bool on) {
            Get<Grid>("Overlay").Visibility=Show(on);
            Get<Grid>("Workspace").IsEnabled=!on;
            Get<Border>("Rail").IsEnabled=!on;
            if(on){Box("ProfileName").Focus();Box("ProfileName").SelectAll();}
            else Btn("Add").Focus();
        }
        bool Browse() {
            var picker=new OpenFileDialog {Filter="Windows application (*.exe)|*.exe",CheckFileExists=true,Multiselect=false,Title="Select a trusted program"};
            if(picker.ShowDialog(window)!=true)return false;
            Box("FileField").Text=picker.FileName;
            if(String.IsNullOrWhiteSpace(Box("ProfileName").Text)) Box("ProfileName").Text=Path.GetFileNameWithoutExtension(picker.FileName);
            return true;
        }
        void ShowLink() {
            bool linked=edit.Options.Count>0;
            Btn("Unlink").Visibility=Show(linked);
            var label=Text("Linked");
            label.Text=linked?Path.GetFileName(edit.Options[0].FileName)+"  ·  "+edit.Options.Count+" switches":"Optional  ·  Link on/off settings from an INI file";
            label.ToolTip=linked?edit.Options[0].FileName:"Connect local settings you want to control in Legend.";
        }
        void Link() {
            var picker=new OpenFileDialog {Filter="Application settings (*.ini)|*.ini",CheckFileExists=true,Title="Select an existing settings file for this program"};
            if(picker.ShowDialog(window)!=true)return;
            try { edit.Options=Option.Discover(picker.FileName); ShowLink(); }
            catch(Exception e){MessageBox.Show(window,e.Message,"Choose settings");}
        }
        void Edit(bool add) {
            if(!Discard())return;
            if(dirty) Render(current);
            fresh=add;
            edit=add?new Entry():Storage.Copy(current);
            Text("EditTitle").Text=add?"New profile":"Edit profile";
            Get<StackPanel>("Paths").Visibility=Show(!edit.Fixed);
            Box("ProfileName").Text=edit.Name; Box("FileField").Text=edit.Program;
            Box("FolderField").Text=edit.Working; Box("Args").Text=edit.Arguments;
            Text("Hint").Text=edit.Fixed?"This profile uses a preconfigured local installation. To use a different program, add a new profile.":"Choose only software you trust. Settings are local. Keep passwords and keys out of the arguments.";
            Get<CheckBox>("Minimize").IsChecked=edit.Minimize;
            Btn("Remove").Visibility=Show(!add);
            ShowLink();
            if(add && !Browse())return;
            Modal(true);
        }
        void Commit() {
            try {
                edit.Name=Box("ProfileName").Text.Trim();
                if(!edit.Fixed) {
                    edit.Program=Box("FileField").Text.Trim().Trim('"');
                    edit.Working=Box("FolderField").Text.Trim().Trim('"');
                    edit.Arguments=Box("Args").Text.Trim();
                }
                edit.Minimize=Get<CheckBox>("Minimize").IsChecked==true;
                if(!edit.Fixed)edit.CheckPaths();
                string old=library.Favorite;
                if(fresh){library.Items.Add(edit); if(library.Items.Count==1) library.Favorite=edit.Id;}
                else library.Items[library.Items.IndexOf(current)]=edit;
                if(!Persist()){
                    if(fresh){library.Items.Remove(edit);library.Favorite=old;}
                    else library.Items[library.Items.IndexOf(edit)]=current;
                    return;
                }
                Modal(false);Render(edit);
            }catch(Exception e){MessageBox.Show(window,e.Message,"Check this profile");}
        }
        void Remove() {
            if(fresh || !Ask("Remove this profile from Legend? The program and its files will stay on your PC."))return;
            int pos=library.Items.IndexOf(current);string id=library.Favorite;
            library.Items.Remove(current);
            if(id==current.Id)library.Favorite=library.Items.Count>0?library.Items[0].Id:"";
            if(!Persist()){library.Items.Insert(pos,current);library.Favorite=id;return;}
            Modal(false); Render(library.Initial());
        }
        async void Run(bool launch) {
            if(current==null || checking || dirty)return;
            var x=current;
            if(launch && !String.IsNullOrEmpty(x.Confirmation) && !Ask(x.Confirmation))return;
            checking=true;
            window.IsEnabled=false;
            Notice("Checking files…",false);
            try {
                var info=await Task.Run(()=>x.Plan());
                if(!launch) {
                    Render(x);
                    if(!Btn("Start").IsEnabled)return;
                    Notice(x.Checks.Count>0?"Profile and "+x.Checks.Count+" required files checked. Nothing launched.":"Program and working folder found. Nothing launched.",false);
                    return;
                }
                if(InUse(x))throw new IOException("Close the active session first.");
                x.CheckIdle();
                if(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("Close Legend and open it again without administrator privileges.");
                var handle=Process.Start(info);
                if(handle==null)throw new IOException("Windows could not open this program.");
                sessions[x.Id]=handle;
                handle.Exited+=delegate {
                    window.Dispatcher.BeginInvoke(new Action(delegate {
                        sessions.Remove(x.Id);
                        int code=handle.ExitCode;handle.Dispose();
                        if(current!=x && !dirty && current!=null && x.Options.Select(o=>o.FileName).Intersect(current.Options.Select(o=>o.FileName),StringComparer.OrdinalIgnoreCase).Any()) Render(current);
                        if(current==x){
                            Render(x);
                            Notice(code==0?"Session ended.":"Program exited with code "+code+". Review the program's logs.",code!=0);
                            if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
                        }
                    }));
                };
                handle.EnableRaisingEvents=true;
                Render(x);
                if(x.Minimize)window.WindowState=WindowState.Minimized;
            } catch(Exception e) {Notice(e.Message,true);}
            finally {window.IsEnabled=true;checking=false;}
        }
    }

    public static class Start {
        [STAThread] public static void Main() {
            bool first;
            using(var mutex=new Mutex(true,@"Local\Legend.Library.2",out first)) {
                if(!first) {MessageBox.Show("Legend is already running. Check the taskbar.","Legend");return;}
                try {
                    var app=new Application();
                    app.Run(new Shell(Storage.PathToLibrary).View);
                } catch(Exception e) {MessageBox.Show(e.Message,"Legend could not open");}
            }
        }
    }
}
