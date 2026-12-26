using System.Drawing.Drawing2D;

partial class MainWindow
{
    static readonly Color Ink=Color.FromArgb(21,42,58), Muted=Color.FromArgb(81,102,117),
        Teal=Color.FromArgb(0,112,101), Mint=Color.FromArgb(220,246,238),
        Rule=Color.FromArgb(220,229,233), Paper=Color.FromArgb(244,248,249);

    readonly Panel page=new(){AutoScroll=true}, content=new BufferedPanel();
    readonly Panel devices=new Surface(), timing=new Surface();
    readonly Label title=new(), badge=new(), sourceName=new(), localName=new(), phoneName=new(),
        heading=new(), leftCaption=new(), rightCaption=new();
    readonly Label[] captions={new(),new(),new()};
    readonly Symbol[] symbols={new(1),new(2),new(3)};
    readonly Symbol logo=new(0);
    readonly Button reset=new();
    readonly RadioButton autoMode=new(),manualMode=new();
    readonly Panel[] lines={new(),new()};
    bool layingOut, built;
    int Px(int value)=>(int)Math.Round(value*DeviceDpi/96.0);
    static Font Type(float size,bool bold=false)=>new("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular);
    static void SetupLabel(Control parent,Label label,string text,Font font,Color color){
        label.Font=font;label.Text=text;label.ForeColor=color;
        label.UseMnemonic=false; label.BackColor=Color.Transparent;
        label.TextAlign=ContentAlignment.MiddleLeft;
        parent.Controls.Add(label);
    }
    static void StyleButton(Control parent,Button button,string text,bool primary=false){
        button.FlatStyle=FlatStyle.Flat;
        button.FlatAppearance.BorderSize=0;
        button.Text=text;button.Font=Type(10,true);button.Cursor=Cursors.Hand;
        button.ForeColor=primary?Color.White:Ink;
        button.BackColor=primary?Teal:Color.White;
        button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,94,87):Mint;
        button.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(0,76,69):Rule;
        parent.Controls.Add(button);
    }
    void BuildInterface(){
        AutoScaleMode=AutoScaleMode.None;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text="TwinWire";Font=Type(10);ForeColor=Ink;BackColor=Paper;
        StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true;
        Controls.Add(page);page.Dock=DockStyle.Fill;page.Controls.Add(content);
        content.Dock=DockStyle.Top;
        content.Controls.Add(logo);
        SetupLabel(content,title,"TwinWire",Type(18,true),Ink);
        SetupLabel(content,code,"USB audio",Type(9.5f),Muted);
        SetupLabel(content,badge,"Starting",Type(9,true),Teal);
        badge.TextAlign=ContentAlignment.MiddleCenter;
        badge.BackColor=Mint;
        SetupLabel(content,status,"",Type(10),Ink);
        content.Controls.Add(devices);
        string[] names={"Audio source","Laptop output","Phone output"};
        for(int i=0;i<3;i++){
            devices.Controls.Add(symbols[i]);
            SetupLabel(devices,captions[i],names[i],Type(9),Muted);
            if(i<2){lines[i].BackColor=Rule;devices.Controls.Add(lines[i]);}
        }
        foreach(var l in new[]{sourceName,localName,phoneName})SetupLabel(devices,l,"",Type(10.5f,true),Ink);
        foreach(var box in new[]{source,local}){
            box.DropDownStyle=ComboBoxStyle.DropDownList;
            box.AccessibleName=box==source?names[0]:names[1];
            box.Font=Type(10);
            devices.Controls.Add(box);
            box.DropDown+=(_,_)=>box.DropDownWidth=Math.Max(box.Width,box.Items.Cast<Choice>()
                .Select(x=>TextRenderer.MeasureText(x.Title,box.Font).Width+Px(38)).DefaultIfEmpty().Max());
        }
        content.Controls.Add(timing);
        foreach(var mode in new[]{autoMode,manualMode}){
            mode.Appearance=Appearance.Button;
            mode.FlatStyle=FlatStyle.Flat;
            mode.FlatAppearance.BorderSize=0;
            mode.FlatAppearance.CheckedBackColor=Teal;
            mode.BackColor=Paper;
            mode.TextAlign=ContentAlignment.MiddleCenter;
            mode.Font=Type(10,true);
            mode.Cursor=Cursors.Hand;
            mode.Text=mode==autoMode?"Auto sync":"Manual sync";
            mode.CheckedChanged+=(_,_)=>{
                mode.ForeColor=mode.Checked?Color.White:Muted;
                mode.FlatAppearance.MouseOverBackColor=mode.Checked?Teal:Mint;
                mode.FlatAppearance.MouseDownBackColor=Teal;
            };
            mode.ForeColor=Muted;
            mode.FlatAppearance.MouseOverBackColor=Mint;
            timing.Controls.Add(mode);
        }
        SetupLabel(timing,heading,"Playback delay",Type(11,true),Ink);
        SetupLabel(timing,delayText,"0 ms",Type(10,true),Teal);
        delayText.TextAlign=ContentAlignment.MiddleRight;
        timing.Controls.Add(delay);
        delay.AccessibleName="Playback delay in 10 millisecond steps";
        SetupLabel(timing,leftCaption,"Delay laptop",Type(9),Muted);
        SetupLabel(timing,rightCaption,"Delay phone",Type(9),Muted);
        rightCaption.TextAlign=ContentAlignment.MiddleRight;
        StyleButton(timing,reset,"Reset");reset.ForeColor=Teal;reset.Font=Type(9,true);
        reset.Click+=(_,_)=>delay.Value=0;
        StyleButton(content,start,"Start sharing",true);
        StyleButton(content,test,"Test clicks");
        test.FlatAppearance.BorderSize=1;test.FlatAppearance.BorderColor=Rule;
        delayText.TextChanged+=(_,_)=>Arrange();
        status.TextChanged+=(_,_)=>RefreshView();
        page.ClientSizeChanged+=(_,_)=>{
            if(layingOut && IsHandleCreated)BeginInvoke(Arrange);
            else Arrange();
        };
        ResizeEnd+=(_,_)=>Arrange();
        DpiChanged+=(_,_)=>BeginInvoke(()=>{SetMinimum();Arrange();});
        SetMinimum();
        var area=Screen.FromControl(this).WorkingArea;
        ClientSize=new Size(Math.Min(Px(476),area.Width-Px(36)),Math.Min(Px(602),area.Height-Px(72)));
        built=true;
        RefreshView();
    }
    void SetMinimum(){
        MinimumSize=SizeFromClientSize(new Size(Px(366),Px(310)));
    }
    void RefreshView(){
        if(!built)return;
        bool active=session!=null;
        autoMode.Visible=manualMode.Visible=automatic!=null;
        bool streaming=active && status.Text.StartsWith("Streaming");
        bool connected=streaming || (active && status.Text.StartsWith("Connected"));
        badge.Text=!active?"Stopped":streaming?"Streaming":connected?"Connected":
            status.Text.Contains("Retrying")?"Waiting":"Connecting";
        badge.BackColor=connected?Mint:active?Color.FromArgb(255,242,208):Rule;
        badge.ForeColor=connected?Teal:active?Color.FromArgb(134,81,0):Muted;
        sourceName.Text=source.Text.Length>0?source.Text:AutoSetup.Cable;
        localName.Text=automatic?.Laptop??local.Text;
        phoneName.Text=automatic?.Phone??"Android media output";
        captions[2].Text=connected?"Phone output  ·  USB  ·  48 kHz stereo":"Phone output  ·  USB";
        source.Visible=local.Visible=!active;
        sourceName.Visible=localName.Visible=active;
        status.Visible=!streaming && !string.IsNullOrEmpty(status.Text);
        Arrange();
    }
    // Text heights are measured at the monitor's DPI. Keep the content scrollable
    // when the screen is short or a device/error message takes extra lines.
    void Arrange(){
        if(!built||layingOut||IsDisposed)return;
        layingOut=true;
        content.SuspendLayout();
        try{
            int width=page.ClientSize.Width;
            int margin=Math.Max(Px(22),(width-Px(606))/2), pad=Px(18);
            int w=width-margin*2;
            if(w<Px(250))return;
            int Measure(Label l,int span)=>TextRenderer.MeasureText(l.Text,l.Font,
                new Size(Math.Max(span,1),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+Px(2);
            int y=Px(19);
            int pill=TextRenderer.MeasureText(badge.Text,badge.Font).Width+Px(24);
            int tx=margin+Px(57), tw=w-Px(64)-pill;
            int th=Measure(title,tw), sub=Measure(code,tw);
            int header=Math.Max(Px(48),th+sub);
            logo.SetBounds(margin,y+(header-Px(46))/2,Px(46),Px(46));
            title.SetBounds(tx,y,tw,th);
            code.SetBounds(tx,y+th,tw,sub);
            badge.SetBounds(margin+w-pill,y+(header-Px(28))/2,pill,Px(28));
            RoundControl(badge,14);
            y+=header+Px(16);
            if(status.Visible){
                int height=Measure(status,w);
                status.SetBounds(margin,y,w,height);
                y+=height+Px(12);
            }
            int row=Px(3);
            int x=pad+Px(48), span=w-x-pad;
            Label[] labels={sourceName,localName,phoneName};
            for(int i=0;i<3;i++){
                ComboBox? box=i==0?source:i==1?local:null;
                bool edit=box!=null && session==null;
                int cap=Measure(captions[i],span), value=edit?box!.PreferredHeight:Measure(labels[i],span);
                int gap=Px(edit?4:1), height=cap+gap+value+Px(24);
                symbols[i].SetBounds(pad,row+(height-Px(36))/2,Px(36),Px(36));
                captions[i].SetBounds(x,row+Px(12),span,cap);
                Control field=edit?box!:labels[i];
                field.SetBounds(x,row+Px(12)+cap+gap,span,value);
                row+=height;
                if(i<2)lines[i].SetBounds(x,row,span,1);
            }
            devices.SetBounds(margin,y,w,row+Px(4));
            y+=devices.Height+Px(13);
            int top=Px(14), inside=w-2*pad;
            if(automatic!=null){
                int modeHeight=Math.Max(Px(34),autoMode.Font.Height+Px(10));
                int modeWidth=(inside-Px(6))/2;
                autoMode.SetBounds(pad,top,modeWidth,modeHeight);
                manualMode.SetBounds(w-pad-modeWidth,top,modeWidth,modeHeight);
                RoundControl(autoMode,7);RoundControl(manualMode,7);
                top+=modeHeight+Px(10);
            }
            int h=Math.Max(Measure(heading,inside/2),Measure(delayText,inside/2));
            heading.SetBounds(pad,top,inside/2,h);
            delayText.SetBounds(pad+inside/2,top,inside-inside/2,h);
            top+=h+Px(5);
            delay.SetBounds(pad,top,inside,Px(32));top+=delay.Height;
            int half=(inside-Px(66))/2;
            int capHeight=Math.Max(Px(26),Measure(leftCaption,half));
            leftCaption.SetBounds(pad,top,half,capHeight);
            reset.SetBounds(pad+half,top,Px(66),capHeight);
            rightCaption.SetBounds(w-pad-half,top,half,capHeight);
            timing.SetBounds(margin,y,w,top+capHeight+Px(11));
            y+=timing.Height+Px(16);
            int main=(w-Px(12))*3/5;
            int buttonHeight=Math.Max(Px(44),start.Font.Height+Px(16));
            start.SetBounds(margin,y,main,buttonHeight);
            test.SetBounds(margin+main+Px(12),y,w-main-Px(12),buttonHeight);
            RoundControl(start,8);RoundControl(test,8);
            int total=y+buttonHeight+Px(20);
            content.Height=total;
            page.Padding=new Padding(0,Math.Max(0,(page.Height-total)/2),0,0);
        }finally{content.ResumeLayout();layingOut=false;}
        if(content.Width!=page.ClientSize.Width)page.PerformLayout();
    }
    static GraphicsPath Rounded(RectangleF bounds,float radius){
        GraphicsPath path=new();
        float d=radius*2;
        path.AddArc(bounds.Left,bounds.Top,d,d,180,90);
        path.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
        path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
        path.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    void RoundControl(Control c,int radius){
        using var path=Rounded(c.ClientRectangle,Px(radius));
        var old=c.Region;c.Region=new Region(path);old?.Dispose();
    }
    class BufferedPanel:Panel{
        public BufferedPanel(){DoubleBuffered=true;ResizeRedraw=true;}
    }
    class Surface:BufferedPanel{
        public Surface(){BackColor=Color.White;}
        protected override void OnPaintBackground(PaintEventArgs e){
            e.Graphics.Clear(Paper);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var path=Rounded(new RectangleF(.5f,.5f,Width-1,Height-1),DeviceDpi/8f);
            using var border=new Pen(Rule,Math.Max(1,DeviceDpi/120f));
            e.Graphics.FillPath(Brushes.White,path);
            e.Graphics.DrawPath(border,path);
        }
    }
    sealed class Symbol:Control{
        readonly int kind;
        public Symbol(int kind){
            this.kind=kind;
            ResizeRedraw=DoubleBuffered=true;
            TabStop=false;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(Width/36f,Height/36f);
            using var bg=new SolidBrush(kind==0?Teal:Color.FromArgb(232,246,242));
            using var tile=Rounded(new RectangleF(0,0,36,36),kind==0?10:18);
            g.FillPath(bg,tile);
            using var p=new Pen(kind==0?Color.White:Teal,kind==0?2.4f:1.55f){
                StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            switch(kind){
                case 0:
                    int[] peaks={3,7,11,5,8,3};
                    for(int j=0;j<peaks.Length;j++)g.DrawLine(p,8+j*4,18-peaks[j],8+j*4,18+peaks[j]);
                    break;
                case 1:
                    for(int j=0;j<3;j++){
                        int bar=12+j*6, knob=j==1?21:15;
                        g.DrawLine(p,bar,10,bar,knob-2);
                        g.DrawLine(p,bar,knob+2,bar,26);
                        g.DrawEllipse(p,bar-2,knob-2,4,4);
                    }
                    break;
                case 2:
                    using(var laptop=Rounded(new RectangleF(10,11,16,11),1.6f))g.DrawPath(p,laptop);
                    g.DrawLine(p,8,25,28,25);
                    break;
                case 3:
                    using(var phone=Rounded(new RectangleF(12,8.5f,12,19),2.2f))g.DrawPath(p,phone);
                    g.DrawLine(p,17,24.5f,19,24.5f);
                    break;
            }
        }
    }

    sealed class DelaySlider:Control{
        int min,current;
        public event EventHandler? ValueChanged;
        public int Minimum{
            get=>min;
            set{min=value;Value=current;Invalidate();}
        }
        public int Value{
            get=>current;
            set{
                int next=Math.Clamp(value,min,50);
                if(current==next)return;
                current=next;Invalidate();
                ValueChanged?.Invoke(this,EventArgs.Empty);
                AccessibilityNotifyClients(AccessibleEvents.ValueChange,-1);
            }
        }
        public DelaySlider(){
            ResizeRedraw=DoubleBuffered=true;TabStop=true;
            Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.Slider;
            BackColor=Color.White;
        }
        int Inset=>Height/3;
        float X(int v)=>Inset+(Width-2*Inset)*(v-min)/(50f-min);
        void Seek(int x)=>Value=(int)Math.Round(min+(x-Inset)*(50.0-min)/Math.Max(1,Width-2*Inset));
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left){Focus();Capture=true;Seek(e.X);}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(Capture && e.Button==MouseButtons.Left)Seek(e.X);
        }
        protected override bool IsInputKey(Keys key)=>key is Keys.Right or Keys.Left or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(key);
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            switch(e.KeyCode){
                case Keys.Left:case Keys.Down:Value--;break;
                case Keys.Right:case Keys.Up:Value++;break;
                case Keys.Home:Value=min;break;
                case Keys.End:Value=50;break;
                default:return;
            }
            e.Handled=true;
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float y=Height/2f,x=X(current),r=Height*.255f;
            using var track=new Pen(Rule,Height*.146f){StartCap=LineCap.Round,EndCap=LineCap.Round};
            g.DrawLine(track,X(min),y,X(50),y);
            track.Color=Teal;
            g.DrawLine(track,X(0),y,x,y);
            using var fill=new SolidBrush(Teal);
            g.FillEllipse(fill,x-r,y-r,2*r,2*r);
            g.FillEllipse(Brushes.White,x-r*.44f,y-r*.44f,r*.88f,r*.88f);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
}
