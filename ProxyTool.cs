using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Workbench {
    public sealed class ProxyTool : IWorkbenchTool {
        public string Id {get{return "network-proxy";}}
        public string Title {get{return "网络代理";}}
        public string Description {get{return "Mihomo · 订阅与分流";}}
        readonly ProxyManager manager;
        readonly Timer timer=new Timer{Interval=3000};
        Panel view;Label state,status,active;
        Button power,system,import,add,file,use,refresh,remove,rules,select,test;
        ComboBox mode,group,node;DataGridView grid;
        Dictionary<string,Selector> groups=new Dictionary<string,Selector>();
        string[] modes={"rule","global","direct"};
        bool busy,disposed,loaded,lastReady;
        int lastPid=-1,directCount;
        public ProxyTool():this(new ProxyManager()){}
        internal ProxyTool(ProxyManager value){manager=value;}
        static Label Heading(string text,int size,int height){
            return new Label{Text=text,AutoEllipsis=true,Height=height,Dock=DockStyle.Top,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Microsoft YaHei UI",size,FontStyle.Bold),ForeColor=Color.FromArgb(24,37,56),Margin=new Padding(0)};
        }
        static ComboBox Choice(string label,int width){
            return new ComboBox{Name=label,AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList,Width=width,Margin=new Padding(0,8,10,0),DropDownWidth=Math.Max(250,width)};
        }
        static FlowLayoutPanel Bar(params Control[] items){
            var panel=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Margin=new Padding(0,3,0,6)};
            panel.Controls.AddRange(items);return panel;
        }
        public Control CreateView(){
            FlowLayoutPanel actions;Panel body;
            view=OrganizerUi.Page(Title,"本机混合端口 127.0.0.1:7897   ·   HTTP / SOCKS5   ·   仅限本机",out actions,out body,out status);
            power=OrganizerUi.Button("启动内核","proxy-power",Power);
            system=OrganizerUi.Button("系统代理","proxy-system",()=>Run(()=>manager.SetSystem(!manager.SystemOn),"系统代理已更新。"));
            mode=Choice("代理模式",104);mode.Items.AddRange(new object[]{"规则模式","全局模式","直连模式"});
            mode.SelectionChangeCommitted+=(s,e)=>{string target=modes[mode.SelectedIndex];Run(()=>manager.SetMode(target),"代理模式已更新。");};
            test=OrganizerUi.Button("测试出口","proxy-test",()=>Run(CheckExit,"HTTPS 测试通过 · example.com"));
            actions.Controls.AddRange(new Control[]{power,system,mode,test});
            body.AutoScroll=true;
            var stack=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Top,ColumnCount=1,Padding=new Padding(0,0,0,8)};
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));body.Controls.Add(stack);
            state=Heading("",13,42);state.Name="proxy-state";stack.Controls.Add(state);
            active=Heading("订阅与配置",11,36);stack.Controls.Add(active);
            grid=OrganizerUi.Grid("proxy-profiles");grid.Height=142;grid.Dock=DockStyle.Top;grid.Margin=new Padding(0,4,0,8);
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;grid.RowTemplate.Height=33;
            grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(218,239,236);grid.DefaultCellStyle.SelectionForeColor=Color.FromArgb(24,37,56);
            grid.Columns.Add("name","配置");grid.Columns.Add("state","状态");grid.Columns.Add("auto","更新间隔");grid.Columns.Add("updated","上次更新");
            grid.Columns[0].FillWeight=37;grid.Columns[1].FillWeight=15;grid.Columns[2].FillWeight=19;grid.Columns[3].FillWeight=29;
            grid.CurrentCellChanged+=(s,e)=>{if(loaded&&!busy)Buttons();};
            grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&use.Enabled)Switch();};
            stack.Controls.Add(grid);
            use=OrganizerUi.Button("切换配置","proxy-switch",Switch);
            refresh=OrganizerUi.Button("更新订阅","proxy-refresh",()=>{int i=Index;Run(()=>manager.Refresh(i),"订阅已更新。");});
            remove=OrganizerUi.Button("删除","proxy-remove",()=>{
                int i=Index;
                if(OrganizerUi.Confirm(view,"从工作台删除所选配置？原始来源不受影响。"))Run(()=>manager.Remove(i),"已删除所选配置。");
            });
            rules=OrganizerUi.Button("分流规则","proxy-rules",EditRules);
            stack.Controls.Add(Bar(use,refresh,rules,remove));
            add=OrganizerUi.Button("添加订阅","proxy-add",Add);
            file=OrganizerUi.Button("导入文件","proxy-file",ImportFile);
            import=OrganizerUi.Button("从 Clash Verge 导入","proxy-verge",()=>{
                if(MessageBox.Show(view,"读取本机 Verge 的订阅、节点选择和分流规则，加密保存到工作台。端口空闲后自动启动，保留原始文件。继续吗？","导入代理配置",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                    Run(manager.Import,"导入完成。");
            });
            stack.Controls.Add(Bar(add,file,import));
            stack.Controls.Add(Heading("策略组与节点",12,46));
            group=Choice("策略组",205);node=Choice("代理节点",238);
            group.SelectedIndexChanged+=(s,e)=>Nodes();
            select=OrganizerUi.Button("应用节点","proxy-select",()=>{
                string key=group.Text,value=node.Text;Run(()=>manager.Select(key,value),"节点已切换。");
            });
            stack.Controls.Add(Bar(group,node,select));
            var hint=Heading("仅显示可以手动切换的策略组。停止内核会中断依赖 7897 的连接。",9,44);
            hint.Font=new Font("Microsoft YaHei UI",9);hint.ForeColor=Color.FromArgb(84,99,117);stack.Controls.Add(hint);
            timer.Tick+=(s,e)=>Run(null,null);
            view.VisibleChanged+=(s,e)=>{if(view.Visible&&loaded)Run(null,null);};
            loaded=true;Display(false,manager.Notice);
            return view;
        }
        int Index {get{return grid.CurrentRow==null?-1:grid.CurrentRow.Index;}}
        void Buttons(){
            bool ok=!manager.Failed,ready=lastReady;int i=Index;
            power.Enabled=ok&&manager.Configured;system.Enabled=test.Enabled=mode.Enabled=ready;
            import.Enabled=ok&&!manager.Configured;add.Enabled=file.Enabled=ok;
            use.Enabled=remove.Enabled=i>=0&&i!=manager.Active;
            refresh.Enabled=i>=0&&!string.IsNullOrEmpty(manager.Profiles[i].Url);
            rules.Enabled=manager.Configured;
            group.Enabled=node.Enabled=select.Enabled=ready&&node.Items.Count>0;
        }
        void Nodes(){
            node.Items.Clear();Selector current;
            if(!groups.TryGetValue(group.Text,out current))return;
            node.Items.AddRange(current.Options);node.SelectedItem=current.Now;
        }
        void Display(bool ready,string message){
            int i=Index;lastReady=ready;
            grid.Rows.Clear();
            var profiles=manager.Profiles;
            for(int n=0;n<profiles.Length;n++){
                var p=profiles[n];
                grid.Rows.Add(p.Name,n==manager.Active?"当前":"",p.Url==""?"本地文件":p.Minutes>0?p.Minutes+" 分钟":"手动",p.Updated>0?DateTimeOffset.FromUnixTimeSeconds(p.Updated).LocalDateTime.ToString("MM-dd HH:mm"):"—");
            }
            if(profiles.Length>0)grid.CurrentCell=grid.Rows[i>=0&&i<profiles.Length?i:manager.Active].Cells[0];
            active.Text=profiles.Length>0?"当前配置   "+manager.Profiles[manager.Active].Name:"订阅与配置";
            power.Text=manager.Enabled?(manager.Waiting?"取消接管":"停止内核"):"启动内核";
            system.Text=manager.SystemOn?"关闭系统代理":"开启系统代理";
            mode.SelectedIndex=profiles.Length>0?Array.IndexOf(modes,manager.SavedMode):-1;
            string chosen=group.Text;group.Items.Clear();node.Items.Clear();
            if(ready){
                group.Items.AddRange(groups.Keys.OrderBy(k=>k=="GLOBAL"?1:0).ToArray());
                if(groups.Count>0)group.SelectedIndex=groups.ContainsKey(chosen)?group.Items.IndexOf(chosen):0;
            }
            state.ForeColor=ready?Color.FromArgb(19,118,101):Color.FromArgb(147,91,32);
            state.Text=manager.Failed?"配置读取失败":!manager.Configured?"请先导入配置或添加 HTTPS 订阅":manager.Waiting?"7897 已占用 · 等待原代理退出":!manager.Enabled?"内核已停止":ready?"Mihomo 运行中   ·   本地代理就绪":"正在等待内核就绪";
            if(ready&&manager.UsesDirectList){
                state.Text+=directCount>0?"   ·   直连域名 "+directCount.ToString("N0"):"   ·   直连规则集未加载";
                if(directCount==0)state.ForeColor=Color.FromArgb(147,91,32);
            }
            status.Text=manager.Waiting?"请从原代理的托盘菜单退出，工作台将自动接管。其他占用不会被强制结束。":message??manager.Notice??"关闭窗口将继续常驻。退出工作台后，内核仍可供其他应用使用。";
            Buttons();
        }
        async void Run(Action action,string message){
            if(disposed||busy){if(action!=null&&!disposed){mode.SelectedIndex=Array.IndexOf(modes,manager.SavedMode);status.Text="正在处理上一项操作，请稍后重试。";}return;}
            busy=true;
            int before=manager.Pid;bool waiting=manager.Waiting;
            if(action!=null){view.Enabled=false;status.Text="正在处理…";}
            try{
                bool ready=false;var notice=manager.Notice;var profile=manager.Configured?manager.Profiles[manager.Active]:null;
                bool changed=action!=null;
                await Task.Run(()=>{
                    if(action!=null)action();
                    else{manager.Tick();manager.RefreshDue();}
                    changed=changed||before!=manager.Pid||manager.Pid!=lastPid||waiting!=manager.Waiting||notice!=manager.Notice||
                        (manager.Configured&&profile!=manager.Profiles[manager.Active]);
                    if(changed||(manager.Owned&&manager.UsesDirectList&&directCount==0)){
                        ready=manager.Ready;
                        groups=ready?manager.Groups():new Dictionary<string,Selector>();
                        directCount=ready&&manager.UsesDirectList?manager.DirectCount():0;
                        changed=true;
                    }
                });
                if(disposed)return;
                if(changed){Display(ready,message);lastPid=manager.Pid;}
            }catch(Exception e){
                if(disposed)return;
                RuntimeLog.Write("proxy",e);
                string error=e is InvalidDataException?"配置未通过验证。请检查订阅格式、分流规则和内核版本。":e is WebException?"网络请求失败，请检查订阅地址与当前网络。":e is InvalidOperationException?"无法切换，请检查是否有其他代理或 PAC 正在生效。":"操作未完成，请检查内核文件、网络和数据目录。";
                Display(lastReady&&manager.Owned,error);lastPid=-1;
            }finally{busy=false;if(!disposed)view.Enabled=true;}
        }
        void CheckExit(){
            var req=WebRequest.CreateHttp("https://example.com/");req.Proxy=new WebProxy("127.0.0.1",manager.Port);
            req.Timeout=12000;req.AllowAutoRedirect=false;
            using(var res=(HttpWebResponse)req.GetResponse())if(res.StatusCode!=HttpStatusCode.OK)throw new WebException();
        }
        void Power(){
            if(!manager.Enabled){Run(manager.Start,"已启用内核。");return;}
            if(manager.Owned&&MessageBox.Show(view,"停止代理会中断服务器隧道的代理出口，以及所有依赖 7897 的应用。确认停止？","停止内核",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            Run(manager.Stop,"已关闭自动接管。");
        }
        void Switch(){int i=Index;Run(()=>manager.Switch(i),"已切换配置。");}
        void ImportFile(){
            using(var dialog=new OpenFileDialog{Filter="Clash 配置|*.yaml;*.yml;*.json",CheckFileExists=true}){
                if(dialog.ShowDialog(view)!=DialogResult.OK)return;
                string path=dialog.FileName;
                Run(()=>manager.Add(new ProxyProfile{Name=Path.GetFileNameWithoutExtension(path),Body=ProxyYaml.Read(path)}),"本地配置已导入。");
            }
        }
        void Add(){
            TableLayoutPanel table;
            using(var form=OrganizerUi.Editor("添加订阅","proxy-subscription",new[]{42,42,42,42,48,48},out table)){
                var name=new TextBox{MaxLength=100};var url=new TextBox{UseSystemPasswordChar=true,MaxLength=8192};
                var via=new CheckBox{Text="通过本机代理下载"};var auto=new CheckBox{Text="每天自动更新",Checked=true};
                OrganizerUi.Field(table,0,"名称",name);OrganizerUi.Field(table,1,"HTTPS 地址",url);
                OrganizerUi.Field(table,2,"下载方式",via);OrganizerUi.Field(table,3,"自动更新",auto);
                var p=new ProxyProfile();
                OrganizerUi.Footer(form,table,4,()=>{
                    p.Name=name.Text.Trim();p.Url=url.Text.Trim();p.ViaProxy=via.Checked;p.Minutes=auto.Checked?1440:0;
                    if(p.Name=="")throw new ArgumentException("请填写订阅名称。");
                    try{ProxyYaml.Address(p.Url);}catch{throw new ArgumentException("请使用有效的 HTTPS 订阅地址。");}
                });
                if(form.ShowDialog(view)==DialogResult.OK)Run(()=>manager.Add(p),"订阅已添加。");
            }
        }
        void EditRules(){
            TableLayoutPanel table;
            using(var form=OrganizerUi.Editor("全局分流规则","proxy-rules-editor",new[]{62,290,40,48},out table)){
                var text=new TextBox{Multiline=true,AcceptsReturn=true,MaxLength=65536,ScrollBars=ScrollBars.Both,WordWrap=false,Text=manager.Rules};
                OrganizerUi.Field(table,0,"优先匹配",new Label{Text="每行一条，排在订阅规则前，更新订阅后保留。\n例如 DOMAIN-SUFFIX,example.org,DIRECT"});
                OrganizerUi.Field(table,1,"规则",text);
                OrganizerUi.Footer(form,table,2,()=>{});
                if(form.ShowDialog(view)==DialogResult.OK){string rulesText=text.Text;Run(()=>manager.SetRules(rulesText),"分流规则已应用。");}
            }
        }
        public void Start(){timer.Start();Run(null,null);}
        public void Dispose(){disposed=true;timer.Stop();timer.Dispose();if(view!=null)view.Dispose();}
    }
}
