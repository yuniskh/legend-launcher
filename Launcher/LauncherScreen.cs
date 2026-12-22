using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

internal sealed partial class LauncherScreen
{
    internal readonly Window Window;
    LauncherConfig config;
    Dictionary<string,string> saved;
    readonly Dictionary<string,string> edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Button> filters=new Dictionary<string,Button>();
    readonly DispatcherTimer searchTimer=new DispatcherTimer(), gameTimer=new DispatcherTimer();
    string group="Display", note="";
    bool settingsPage, isBusy, error, closingToPlay, verifying;
    static readonly string[] Pinned={"resolution","upscaler","upscaler_mode","upscaler_sharpening","hdr","exposure","frame_rate","frame_generation","frame_generator","reflex","texture_detail","console_mode","language","hud_scale","hud_placement","first_person"};
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
    internal T Get<T>(string name) where T:FrameworkElement {return (T)Window.FindName(name);}
    internal LauncherScreen(LauncherConfig config)
    {
        this.config=config;saved=config.Load();isBusy=config.GameBusy();
        using(var xml=LegendsLauncher.Resource("launcher.xaml"))Window=(Window)XamlReader.Load(xml);
        var area=SystemParameters.WorkArea;
        Window.MinWidth=Math.Min(Window.MinWidth,area.Width);Window.MinHeight=Math.Min(Window.MinHeight,area.Height);
        Window.Width=Math.Min(Window.Width,area.Width);Window.Height=Math.Min(Window.Height,area.Height);
        using(var art=LegendsLauncher.Resource("cover.png")){
            var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=1600;image.StreamSource=art;image.EndInit();image.Freeze();
            Get<Border>("HeroPicture").Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
        }
        Window.SourceInitialized+=delegate{
            try{int enable=1;var handle=new WindowInteropHelper(Window).Handle;if(DwmSetWindowAttribute(handle,20,ref enable,4)!=0)DwmSetWindowAttribute(handle,19,ref enable,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        };
        Get<Button>("HomeTab").Click+=delegate{ShowPage(false);};
        Get<Button>("SettingsTab").Click+=delegate{ShowPage(true);};
        Get<Button>("EditButton").Click+=delegate{ShowPage(true);};
        Get<Button>("RuntimeButton").Click+=delegate{PickRuntime();};
        Get<Button>("VodkaButton").Click+=delegate{SelectRuntime(true);};
        Get<Button>("LarpButton").Click+=delegate{SelectRuntime(false);};
        Get<Button>("VerifyButton").Click+=delegate{VerifyRuntime();};
        Get<Button>("FolderButton").Click+=delegate{PickGame();};
        Get<Button>("PlayButton").Click+=delegate{Play();};
        Get<Button>("ReloadButton").Click+=delegate{Reload();};
        Get<Button>("ApplyButton").Click+=delegate{Apply();};
        Get<Button>("ClearSearch").Click+=delegate{Get<TextBox>("SearchBox").Clear();Get<TextBox>("SearchBox").Focus();};
        searchTimer.Interval=TimeSpan.FromMilliseconds(130);
        searchTimer.Tick+=delegate{searchTimer.Stop();RenderSettings();};
        Get<TextBox>("SearchBox").TextChanged+=delegate{
            bool empty=Get<TextBox>("SearchBox").Text.Length==0;
            Get<TextBlock>("SearchHint").Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            Get<Button>("ClearSearch").Visibility=empty?Visibility.Collapsed:Visibility.Visible;
            searchTimer.Stop();searchTimer.Start();
        };
        foreach(var label in new[]{"Display","Performance","Camera & HUD","Advanced","All"}){
            string target=label;var b=new Button{Content=label,Style=(Style)Window.FindResource("Tab"),Margin=new Thickness(0,0,5,2),Padding=new Thickness(12,5,12,5)};
            b.Click+=delegate{group=target;Get<TextBox>("SearchBox").Clear();searchTimer.Stop();RenderSettings();};
            filters.Add(label,b);Get<WrapPanel>("Filters").Children.Add(b);
        }
        Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(!Get<Grid>("Shell").IsEnabled||(Keyboard.Modifiers & ModifierKeys.Control)==0)return;
            if(e.Key==Key.F && this.config.RuntimePresent){ShowPage(true);Get<TextBox>("SearchBox").Focus();Get<TextBox>("SearchBox").SelectAll();e.Handled=true;}
            if(e.Key==Key.S){if(edits.Count>0)Apply();e.Handled=true;}
        };
        Window.Closing+=Closing;
        gameTimer.Interval=TimeSpan.FromSeconds(3);
        gameTimer.Tick+=delegate{bool b=this.config.GameBusy();if(b!=isBusy){isBusy=b;if(!b && edits.Count==0)Reload(false);else Update();}};
        Window.Loaded+=delegate{gameTimer.Start();};
        Window.Closed+=delegate{gameTimer.Stop();searchTimer.Stop();};
        Window.Activated+=delegate{
            if(edits.Count!=0||this.config.GameBusy())return;
            try{
                var disk=this.config.Load();
                if(disk.Any(p=>!Setting.Same(saved[p.Key],p.Value))){saved=disk;if(settingsPage)RenderSettings();Update();}
            }catch(Exception e){Notice(e.Message,true);}
        };
        ConfigureInstaller();
        WireMultiplayer();
        ShowPage(false);
    }
    partial void ConfigureInstaller();
    partial void RefreshInstaller();
    internal void SelectRuntime(bool vodka, string root=null){
        if(verifying||isBusy)return;
        if(edits.Count!=0){Notice("Apply or discard your edits in Settings before switching.",true);return;}
        try{
            var next=new LauncherConfig(config.Home,root,vodka);
            if(root!=null)next.RememberRuntime();
            var nextSaved=next.Load();
            config=next;saved=nextSaved;
            group="Display";Get<TextBox>("SearchBox").Clear();searchTimer.Stop();
            note="";error=false;inspectedRoot=null;
            ShowPage(false);
        }catch(Exception e){Notice(e.Message,true);}
    }
    void PickRuntime(){
        if(verifying || isBusy)return;
        if(edits.Count!=0){Notice("Apply or discard your edits in Settings before changing folders.",true);return;}
        using(var picker=new Forms.FolderBrowserDialog()){
            picker.Description="Select the "+config.RuntimeName+" folder containing "+(config.Vodka?"vodka.exe.":@"bin\larp.exe.");
            picker.ShowNewFolderButton=false;
            if(config.RuntimePresent)picker.SelectedPath=config.Root;
            if(picker.ShowDialog(new WindowOwner(new WindowInteropHelper(Window).Handle))!=Forms.DialogResult.OK)return;
            SelectRuntime(config.Vodka,picker.SelectedPath);
            if(!error && config.RuntimePresent)VisualCppReady();
        }
    }
    string Value(string key){string value;return edits.TryGetValue(key,out value)?value:saved[key];}
    string Shown(string key){return config.ByKey[key].Display(Value(key));}
    void Notice(string message,bool isError){note=message;error=isError;Update();}
    internal void ShowPage(bool settings){
        settingsPage=settings;
        Get<ScrollViewer>("HomePage").Visibility=settings?Visibility.Collapsed:Visibility.Visible;
        Get<Grid>("SettingsPage").Visibility=settings?Visibility.Visible:Visibility.Collapsed;
        Get<Button>("HomeTab").Tag=settings?null:"selected";Get<Button>("SettingsTab").Tag=settings?"selected":null;
        if(settings)RenderSettings();Update();
    }
    string inspectedRoot=null,driverText=null;
    string ProfileLabel(){
        if(inspectedRoot==config.Root && driverText!=null)return driverText;
        inspectedRoot=config.Root;
        driverText="Portable build   ·   Local settings";
        try{
            using(var db=new ShaderProfile()){
                var s=db.Read(config.RuntimeExe);
                if(!s.Local || !s.HasValue)driverText="NVIDIA   ·   Default shader memory";
                else if(s.Value>0 && s.Value%1048576==0)
                    driverText="NVIDIA shader memory   ·   "+(s.Value/1048576).ToString("N0")+" MiB";
                else driverText="NVIDIA   ·   Custom driver profile";
            }
        }catch(Exception){ /* Optional read-only status. Other GPUs need no driver integration. */ }
        return driverText;
    }
    void Update(){
        bool installed=config.RuntimePresent;bool ready=installed && config.GamePresent();bool changed=edits.Count>0;
        Get<TextBlock>("StatResolution").Text=Shown("resolution");
        Get<TextBlock>("StatQuality").Text=(Value("upscaler")=="dlss"?"DLSS ":"")+Shown("upscaler_mode");
        Get<TextBlock>("StatGeneration").Text=Shown("frame_generation");Get<TextBlock>("StatRate").Text=Shown("frame_rate");
        Get<TextBlock>("HeroRuntime").Text=config.RuntimeName+"   /   "+Shown("console_mode");
        Get<Button>("VodkaButton").Tag=config.Vodka?"selected":null;
        Get<Button>("LarpButton").Tag=config.Vodka?null:"selected";
        Get<Button>("VodkaButton").IsEnabled=Get<Button>("LarpButton").IsEnabled=!isBusy&&!verifying;
        Get<TextBlock>("SaveTip").Text=installed?ProfileLabel():config.Vodka?"Select your existing VODKA 0.9.0 installation":"Set up "+config.ShortName+" to continue";
        Get<TextBlock>("SettingsTitle").Text=config.RuntimeName+" settings";
        Get<TextBlock>("RuntimeLabel").Text=config.RuntimeName+" folder";
        Get<TextBlock>("RuntimePath").Text=installed?config.Root:"Choose the folder containing "+(config.Vodka?"vodka.exe":@"bin\larp.exe");
        Get<TextBlock>("RuntimePath").ToolTip=installed?config.Root:null;
        Get<Button>("RuntimeButton").IsEnabled=!verifying&&!isBusy;
        Get<Button>("EditButton").IsEnabled=Get<Button>("SettingsTab").IsEnabled=installed;
        if(!installed)foreach(var key in new[]{"StatResolution","StatQuality","StatGeneration","StatRate"})Get<TextBlock>(key).Text="—";
        string folder=config.GameFolder();
        string folderName=String.IsNullOrWhiteSpace(folder)?"":Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
        Get<TextBlock>("FolderPath").Text=String.IsNullOrWhiteSpace(folder)?"Choose your installed game folder":String.IsNullOrEmpty(folderName)?folder:folderName;
        Get<TextBlock>("FolderPath").ToolTip=folder;
        Get<TextBlock>("PlayLabel").Text=isBusy?"Game running":!installed?"Choose "+config.ShortName:!ready?"Choose game folder":changed?"Apply and play":config.Vodka?"Story Mode":"Play LARP City";
        PaintMultiplayer(ready,changed);
        AutomationProperties.SetName(Get<Button>("PlayButton"),Get<TextBlock>("PlayLabel").Text);
        Get<Button>("PlayButton").IsEnabled=!isBusy&&!verifying;Get<Button>("FolderButton").IsEnabled=!isBusy&&!verifying;
        Get<Button>("ApplyButton").IsEnabled=installed&&changed&&!verifying&&!isBusy;
        Get<Button>("VerifyButton").IsEnabled=ready&&!isBusy&&!verifying;
        Get<Button>("ReloadButton").Content=changed?"Discard edits":"Reload";
        Get<TextBlock>("DirtyLabel").Text=changed?(edits.Count+" unsaved "+(edits.Count==1?"change":"changes")):"All changes saved";
        string state=note!=""?note:isBusy?"Game running. Close it to apply settings.":changed?"Changes ready to apply":ready?config.ShortName+" selected. Each runtime keeps its own saves.":installed?"Game folder required":config.ShortName+" folder required";
        RefreshInstaller();
        Get<TextBlock>("StatusLine").Text=state;
        Get<System.Windows.Shapes.Ellipse>("StatusDot").Fill=(Brush)Window.FindResource(error||!ready||changed?"Peach":"Mint");
    }
    void SetValue(Setting s,string value){
        if(Setting.Same(value,saved[s.Key]))edits.Remove(s.Key);else edits[s.Key]=value;
        note="";error=false;Update();
    }
    internal void Reload(bool announce=true){
        try{saved=config.Load();edits.Clear();isBusy=config.GameBusy();note=announce?"Loaded the saved settings.":"";error=false;
            if(settingsPage)RenderSettings();Update();}
        catch(Exception e){Notice(e.Message,true);}
    }
    internal bool Apply(){
        try{saved=config.Save(edits,saved);edits.Clear();if(settingsPage)RenderSettings();Notice("Settings saved for the next launch.",false);return true;}
        catch(Exception e){Notice(e.Message,true);return false;}
    }
    void PickGame(){
        using(var picker=new Forms.FolderBrowserDialog()){
            picker.Description="Choose the installed game folder containing game_scarlett_master.exe";picker.ShowNewFolderButton=false;
            string current=config.GameFolder();if(Directory.Exists(current))picker.SelectedPath=current;
            if(picker.ShowDialog(new WindowOwner(new WindowInteropHelper(Window).Handle))!=Forms.DialogResult.OK)return;
            try{config.SetGameFolder(picker.SelectedPath);Notice("Game folder selected.",false);}catch(Exception e){Notice(e.Message,true);}
        }
    }
    sealed class WindowOwner : Forms.IWin32Window{
        readonly IntPtr handle;internal WindowOwner(IntPtr handle){this.handle=handle;}public IntPtr Handle{get{return handle;}}
    }
    void VerifyRuntime(){
        if(verifying||isBusy||!VisualCppReady())return;
        inspectedRoot=null;
        verifying=true;Notice("Checking "+config.RuntimeName+"…",false);
        var ui=Window.Dispatcher;
        Task.Run(delegate{
            string failure=null;
            try{
                config.ValidateGame();
                config.CheckFaster();
            }catch(Exception e){failure=e.Message;}
            ui.BeginInvoke(new Action(delegate{verifying=false;Notice(failure??config.ShortName+" executable matched. Required files found.",failure!=null);}));
        });
    }
    void Play(){
        try{
            if(verifying||isBusy)return;
            if(!config.RuntimePresent){InstallSelected();return;}
            if(!VisualCppReady())return;
            if(!config.GamePresent()){PickGame();return;}
            if(edits.Count>0&&!Apply())return;
            config.StartGame();if(LegendsLauncher.CanLaunch){closingToPlay=true;Window.Close();}
        }catch(Exception e){Notice(e.Message,true);}
    }
    void Closing(object sender,CancelEventArgs e){
        if(verifying){e.Cancel=true;if(download!=null)download.Cancel();Notice("Finishing the runtime check…",false);return;}
        if(closingToPlay||edits.Count==0)return;
        var answer=MessageBox.Show(Window,"Save your settings before closing?","Legends Launcher",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
        if(answer==MessageBoxResult.Cancel || (answer==MessageBoxResult.Yes&&!Apply()))e.Cancel=true;
    }
    static int Rank(Setting s){int n=Array.IndexOf(Pinned,s.Key);return n<0?100:n;}
    static string SearchWords(string text){return Regex.Replace(text,@"[\s_\-]+"," ").Trim();}
    static bool MatchesSearch(Setting s,string query){
        string aliases="";
        switch(s.Key){
            case "resolution": aliases="720p 936p 1080p 1440p 2160p 4K UHD ultrawide";break;
            case "frame_rate": aliases="FPS cap limit";break;
            case "frame_generation": case "frame_generator": aliases="FG interpolation multi frame generation";break;
            case "sync_interval": aliases="VSync vertical sync";break;
            case "exposure": case "gamma": aliases="brightness";break;
        }
        string haystack=SearchWords(s.Label+" "+s.Key+" "+s.Help+" "+aliases+" "+String.Join(" ",s.Choices));
        return haystack.IndexOf(SearchWords(query),StringComparison.CurrentCultureIgnoreCase)>=0;
    }
    internal void RenderSettings(){
        string query=Get<TextBox>("SearchBox").Text.Trim();
        foreach(var kv in filters)kv.Value.Tag=query.Length==0 && kv.Key==group?"selected":null;
        var candidates=config.Specs.Where(s=>query.Length==0?(group=="All"||s.Group==group):MatchesSearch(s,query));
        var list=candidates.OrderBy(Rank).ThenBy(s=>s.Label,StringComparer.CurrentCultureIgnoreCase).ToList();
        var target=Get<StackPanel>("OptionsList");target.Children.Clear();
        var message=Get<TextBlock>("GroupNote");
        message.Text=query.Length>0?list.Count+(list.Count==1?" match":" matches")+" across all settings":
            group=="Advanced"?"Experimental options may have no visible effect.":"";
        message.Visibility=message.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        if(list.Count==0)target.Children.Add(new TextBlock{Text="No matching settings. Try a name such as shadows, water, or Reflex.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,20,8,20),Foreground=(Brush)Window.FindResource("Muted")});
        foreach(var setting in list)target.Children.Add(Row(setting));
        Get<ScrollViewer>("OptionsScroll").ScrollToTop();
    }
    FrameworkElement Row(Setting s){
        var wrap=new Border{BorderBrush=(Brush)Window.FindResource("Line"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(4,11,4,11)};
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(185)});
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,17,0)};
        var head=new WrapPanel();head.Children.Add(new TextBlock{Text=s.Label,Foreground=(Brush)Window.FindResource("Text"),FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        if(s.Experimental)head.Children.Add(new TextBlock{Text="Experimental",Foreground=(Brush)Window.FindResource("Peach"),FontSize=11,Margin=new Thickness(8,2,0,0)});
        text.Children.Add(head);
        var help=new TextBlock{Text=s.Help,Foreground=(Brush)Window.FindResource("Muted"),FontSize=12,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=36,Margin=new Thickness(0,3,0,0)};
        help.ToolTip=new ToolTip{Content=new TextBlock{Text=s.Help,MaxWidth=420,TextWrapping=TextWrapping.Wrap}};if(s.Help!=s.Label)text.Children.Add(help);grid.Children.Add(text);
        FrameworkElement editor;
        {
            var combo=new ComboBox{Tag=s.Key,VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch,IsTextSearchEnabled=true};
            AutomationProperties.SetName(combo,s.Label);AutomationProperties.SetHelpText(combo,s.Help);
            string value=Value(s.Key);var choices=new List<string>(s.Choices);
            if(!choices.Any(v=>Setting.Same(v,value)))choices.Add(value);
            foreach(var v in choices){
                var item=new ComboBoxItem{Content=s.Display(v),Tag=v};combo.Items.Add(item);if(Setting.Same(v,value))combo.SelectedItem=item;
            }
            combo.SelectionChanged+=delegate{var item=combo.SelectedItem as ComboBoxItem;if(item!=null)SetValue(s,(string)item.Tag);};
            combo.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){if(!combo.IsDropDownOpen){e.Handled=true;var scroll=Get<ScrollViewer>("OptionsScroll");scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*0.45);}};
            editor=combo;
        }
        Grid.SetColumn(editor,1);grid.Children.Add(editor);wrap.Child=grid;return wrap;
    }
    internal void SmokeCheck(){
        ShowPage(true);
        if(!config.ByKey.ContainsKey("frame_generation") || Get<StackPanel>("OptionsList").Children.Count==0)throw new InvalidDataException("Settings failed to load.");
        Get<TextBox>("SearchBox").Text="water";searchTimer.Stop();RenderSettings();
        if(Get<StackPanel>("OptionsList").Children.Count<2)throw new InvalidDataException("Settings search failed.");
        Get<TextBox>("SearchBox").Clear();searchTimer.Stop();ShowPage(false);
        if(edits.Count!=0 || Get<TextBlock>("StatRate").Text.Length==0)throw new InvalidDataException("Graphics summary failed its check.");
    }
}
