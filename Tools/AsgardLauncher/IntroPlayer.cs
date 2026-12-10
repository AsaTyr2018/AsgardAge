using System.Diagnostics;
using System.Security.Cryptography;
using Wpf=System.Windows;
using Controls=System.Windows.Controls;
using Media=System.Windows.Media;
using Input=System.Windows.Input;

namespace AsgardLauncher;

internal sealed record IntroPlayback(string Outcome,bool Opened=false,bool Advanced=false,bool HasAudio=false,double Duration=0,int Width=0,int Height=0);

/// <summary>Local, reviewed trailer before requesting a fresh game launch ticket. No network media.</summary>
internal static class IntroPlayer
{
    internal const string AssetName="asgardage-intro-v1.mp4";
    internal const string Sha256="6da082b5e947cb3f3a37ba6a0dc3061a979730fe2c24114fb805b5cb629bc4e7";
    internal static string AssetPath=>Path.Combine(AppContext.BaseDirectory,"Assets",AssetName);
    internal static bool Matches(Stream input)=>Convert.ToHexString(SHA256.HashData(input)).Equals(Sha256,StringComparison.OrdinalIgnoreCase);
    internal static IntroPlayback Play(IWin32Window? owner=null,bool diagnostic=false,string? exercise=null)
    {
        try
        {
            // Hold a read-only sharing lock through playback so the verified bytes cannot be replaced.
            using var input=new FileStream(AssetPath,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!Matches(input))return new("Unverified");
            var window=new IntroWindow(diagnostic,exercise);
            if(owner is not null)new System.Windows.Interop.WindowInteropHelper(window){Owner=owner.Handle};
            window.ShowDialog();return window.Result;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
        {return new("Unavailable");}
    }

    private sealed class IntroWindow:Wpf.Window
    {
        private readonly Controls.MediaElement _media;
        private readonly Controls.Button _skip;
        private readonly System.Windows.Threading.DispatcherTimer _timer=new(){Interval=TimeSpan.FromMilliseconds(100)};
        private readonly Stopwatch _clock=new();
        private readonly string? _exercise;
        private bool _finished,_opened,_advanced,_audio;
        private double _duration,_lastPosition,_lastAdvance;
        private int _width,_height;
        internal IntroPlayback Result {get;private set;}=new("Unavailable");
        internal IntroWindow(bool diagnostic,string? exercise)
        {
            _exercise=exercise;
            Title="AsgardAge · Intro";Background=Media.Brushes.Black;WindowStyle=Wpf.WindowStyle.None;
            ResizeMode=Wpf.ResizeMode.NoResize;ShowInTaskbar=false;
            if(diagnostic){Width=640;Height=360;Left=-30000;Top=-30000;ShowActivated=false;}
            else{WindowStartupLocation=Wpf.WindowStartupLocation.CenterOwner;WindowState=Wpf.WindowState.Maximized;}
            var grid=new Controls.Grid();Content=grid;
            _media=new Controls.MediaElement{LoadedBehavior=Controls.MediaState.Manual,UnloadedBehavior=Controls.MediaState.Close,Stretch=Media.Stretch.Uniform,Volume=diagnostic?0:1,Source=new Uri(AssetPath)};
            grid.Children.Add(_media);
            var loading=new Controls.TextBlock{Text=UiText.T("Preparing your adventure…"),Foreground=Media.Brushes.White,FontSize=18,HorizontalAlignment=Wpf.HorizontalAlignment.Center,VerticalAlignment=Wpf.VerticalAlignment.Center};grid.Children.Add(loading);
            var buttons=new Controls.StackPanel{Orientation=Controls.Orientation.Horizontal,HorizontalAlignment=Wpf.HorizontalAlignment.Right,VerticalAlignment=Wpf.VerticalAlignment.Bottom,Margin=new Wpf.Thickness(24)};
            var mute=Button(UiText.T("Mute"));_skip=Button(UiText.T("Skip intro")+"  ·  Esc");
            mute.Click+=(_,_)=>{_media.IsMuted=!_media.IsMuted;mute.Content=UiText.T(_media.IsMuted?"Sound on":"Mute");};
            _skip.Click+=(_,_)=>Finish("Skipped");buttons.Children.Add(mute);buttons.Children.Add(_skip);grid.Children.Add(buttons);
            PreviewKeyDown+=(_,e)=>{if(e.Key is Input.Key.Escape or Input.Key.Enter or Input.Key.Space){e.Handled=true;Finish("Skipped");}};
            _media.MediaOpened+=(_,_)=>{_opened=true;_audio=_media.HasAudio;_width=_media.NaturalVideoWidth;_height=_media.NaturalVideoHeight;_duration=_media.NaturalDuration.HasTimeSpan?_media.NaturalDuration.TimeSpan.TotalSeconds:0;loading.Visibility=Wpf.Visibility.Collapsed;};
            _media.MediaEnded+=(_,_)=>Finish("Completed");
            _media.MediaFailed+=(_,_)=>Finish("Failed");
            Loaded+=(_,_)=>{_clock.Start();_timer.Start();_media.Play();};
            _timer.Tick+=(_,_)=>Tick();
            Closed+=(_,_)=>{_timer.Stop();_media.Stop();_media.Close();_media.Source=null;if(!_finished){_finished=true;Result=Snapshot("Skipped");}};
        }
        private static Controls.Button Button(string text)=>new(){Content=text,Padding=new Wpf.Thickness(18,10,18,10),Margin=new Wpf.Thickness(6,0,0,0),Foreground=Media.Brushes.Black,Background=new Media.SolidColorBrush(Media.Color.FromRgb(229,199,137)),BorderThickness=new Wpf.Thickness(1),FontSize=14};
        private IntroPlayback Snapshot(string outcome)=>new(outcome,_opened,_advanced,_audio,_duration,_width,_height);
        private void Finish(string outcome){if(_finished)return;_finished=true;Result=Snapshot(outcome);Close();}
        private void Tick()
        {
            var elapsed=_clock.Elapsed.TotalSeconds;var position=_media.Position.TotalSeconds;
            if(position>_lastPosition+.01){_lastAdvance=elapsed;_lastPosition=position;if(position>.1)_advanced=true;}
            if(_advanced&&position>1&&_exercise is not null)
            {
                if(_exercise=="button")_skip.RaiseEvent(new Wpf.RoutedEventArgs(Controls.Primitives.ButtonBase.ClickEvent));
                else if(_exercise=="escape")RaiseEvent(new Input.KeyEventArgs(Input.Keyboard.PrimaryDevice,Wpf.PresentationSource.FromVisual(this)!,Environment.TickCount,Input.Key.Escape){RoutedEvent=Input.Keyboard.PreviewKeyDownEvent});
                return;
            }
            if((!_opened&&elapsed>10)||(_opened&&elapsed-_lastAdvance>10)||elapsed>Math.Min(180,(_duration>0?_duration:80)+10))Finish("TimedOut");
        }
    }
}
