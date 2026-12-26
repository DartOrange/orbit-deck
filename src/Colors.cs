using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static OrbitDeck.DeckFace;

namespace OrbitDeck;

partial class Editor
{
    static Color Hsv(double hue,double saturation,double brightness)
    {
        double v=brightness/100, c=v*saturation/100, x=c*(1-Math.Abs(hue/60%2-1));
        var (r,g,b)=((int)(hue/60)%6) switch {
            0 => (c,x,0d), 1 => (x,c,0d), 2 => (0d,c,x),
            3 => (0d,x,c), 4 => (x,0d,c), _ => (c,0d,x)
        };
        byte Channel(double n) => (byte)Math.Round(255*(n+v-c));
        return Color.FromRgb(Channel(r),Channel(g),Channel(b));
    }

    void Palette(string label,string selected,Action<string> set,bool inherit,bool background=false)
    {
        Caption(label);
        var wrap=new WrapPanel();
        if (inherit) wrap.Children.Add(Btn(background ? "Transparent" : "Auto",()=>{ set(""); Rebuild(); },selected==""));
        foreach (string color in Profile.Colors.Concat(library.Palette).Append(selected).Where(Profile.IsColor).Distinct())
        {
            var sample=new Ellipse { Width=18,Height=18,Fill=Ink(color) };
            var button=Btn(sample,()=>{ set(color); Rebuild(); },selected==color);
            button.Margin=new Thickness(3,2,0,2);
            button.Padding=new Thickness(5);
            button.ToolTip=color;
            if (selected==color) button.BorderBrush=Brushes.White;
            if (library.Palette.Contains(color))
            {
                var remove=new MenuItem { Header="Remove from saved colors" };
                remove.Click+=(_,_)=>{ library.Palette.Remove(color); Rebuild(); };
                button.ContextMenu=new ContextMenu();
                button.ContextMenu.Items.Add(remove);
            }
            wrap.Children.Add(button);
        }
        var picker=new StackPanel { Visibility=Visibility.Collapsed };
        var toggle=Btn("Hue…",()=>{
            if (picker.Children.Count==0) BuildPicker(picker,selected=="" ? draft.Accent : selected,set);
            picker.Visibility=picker.IsVisible ? Visibility.Collapsed : Visibility.Visible;
            if (picker.Visibility==Visibility.Visible) picker.BringIntoView();
        });
        toggle.Margin=new Thickness(4,2,0,2);
        toggle.Padding=new Thickness(9,5,9,5);
        wrap.Children.Add(toggle);
        Panel.Children.Add(wrap);
        Panel.Children.Add(picker);
    }

    void BuildPicker(StackPanel picker,string initial,Action<string> set)
    {
        var c=Ink(initial).Color;
        var rgb=System.Drawing.Color.FromArgb(c.R,c.G,c.B);
        double peak=Math.Max(c.R,Math.Max(c.G,c.B)), low=Math.Min(c.R,Math.Min(c.G,c.B));
        Slider Channel(string name,int max,double start)
        {
            var row=new DockPanel { Margin=new Thickness(0,6,0,0) };
            var title=Text(name,13,"#C1C5E2");
            title.Width=78;
            row.Children.Add(title);
            var number=Text(Math.Round(start).ToString(),13);
            number.Width=32;
            number.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(number,Dock.Right);
            row.Children.Add(number);
            var slider=new Slider { Maximum=max,Value=start,IsSnapToTickEnabled=true,
                IsMoveToPointEnabled=true,TickFrequency=1,VerticalAlignment=VerticalAlignment.Center };
            slider.ValueChanged+=(_,_)=>number.Text=slider.Value.ToString("0");
            if (max==360)
            {
                var gradient=new LinearGradientBrush { EndPoint=new Point(1,0) };
                for(int i=0;i<=6;i++) gradient.GradientStops.Add(new GradientStop(Hsv(i*60,100,100),i/6d));
                var bar=new Grid();
                bar.Children.Add(new Border { Background=gradient,Height=23,CornerRadius=new CornerRadius(5) });
                bar.Children.Add(slider);
                row.Children.Add(bar);
            }
            else row.Children.Add(slider);
            picker.Children.Add(row);
            return slider;
        }
        var hue=Channel("Hue",360,rgb.GetHue());
        var saturation=Channel("Saturation",100,peak==0 ? 0 : 100*(1-low/peak));
        var value=Channel("Brightness",100,100*peak/255);
        var sample=new Border { Width=42,Height=29,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,10,0) };
        var hex=Text(initial);
        void PreviewColor()
        {
            var color=Hsv(hue.Value,saturation.Value,value.Value);
            sample.Background=new SolidColorBrush(color);
            hex.Text=$"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }
        foreach(var slider in new[]{hue,saturation,value}) slider.ValueChanged+=(_,_)=>PreviewColor();
        PreviewColor();
        var footer=new DockPanel { Margin=new Thickness(0,8,0,6) };
        var apply=Btn("Use & save color",()=>{
            if (!Profile.Colors.Contains(hex.Text) && !library.Palette.Contains(hex.Text)) library.Palette.Add(hex.Text);
            set(hex.Text);
            Rebuild();
        },true);
        DockPanel.SetDock(apply,Dock.Right);
        footer.Children.Add(apply);
        footer.Children.Add(sample);
        footer.Children.Add(hex);
        picker.Children.Add(footer);
    }
}
