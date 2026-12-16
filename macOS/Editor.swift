import SwiftUI

func normalize(_ input:String) -> String? {
    var raw = input.replacingOccurrences(of:":",with:"")
    if raw.isEmpty { return "" }
    guard raw.count <= 4, raw.allSatisfy({$0.isNumber}) else { return nil }
    if raw.count <= 2 { raw += "00" }
    guard let h = Int(raw.dropLast(2)), let m = Int(raw.suffix(2)), h < 24, m < 60 else {return nil}
    return String(format:"%02d:%02d",h,m)
}

struct Wheel:NSViewRepresentable {
    var count:Int
    @Binding var value:Int
    class Column:NSView {
        var change:((Int)->Void)?
        var labels = [NSTextField]()
        var remainder:CGFloat = 0
        override func scrollWheel(with event:NSEvent) {
            remainder += event.hasPreciseScrollingDeltas ? event.scrollingDeltaY : CGFloat(event.scrollingDeltaY.sign == .minus ? -24 : 24)
            let steps = Int(remainder/24)
            if steps != 0 {change?(-steps);remainder -= CGFloat(steps*24)}
        }
        override func mouseDown(with event:NSEvent) {
            let y = convert(event.locationInWindow,from:nil).y
            change?(y > 60 ? -1 : (y < 30 ? 1 : 0))
        }
    }
    func makeNSView(context:Context) -> Column {
        let v = Column()
        for i in 0..<3 {
            let label = NSTextField(labelWithString:"")
            label.frame = NSRect(x:0,y:CGFloat(2-i)*30+3,width:70,height:24)
            label.alignment = .center
            label.font = .systemFont(ofSize:i == 1 ? 18:15,weight:i == 1 ? .semibold:.regular)
            label.textColor = i == 1 ? .labelColor:.secondaryLabelColor
            v.addSubview(label)
            v.labels.append(label)
        }
        return v
    }
    func updateNSView(_ v:Column,context:Context){
        v.change = { step in value = (value+step%count+count)%count }
        for i in 0..<3 {v.labels[i].stringValue = String(format:"%02d",(value+i-1+count)%count)}
    }
}
struct Editor:View {
    @ObservedObject var store:Store
    @State var event:Event
    @State var active = ""
    @State var hour = 9
    @State var minute = 0
    @State var text = ""
    @State var manual = false
    @State var warning = ""
    @AppStorage("motion") var motion = 1
    @AppStorage("skin") var skin = 0
    @Environment(\.dismiss) var dismiss
    func setTime(_ value:String){
        let parts = (value.isEmpty ? "09:00" : value).split(separator:":")
        hour = Int(parts[0])!
        minute = Int(parts[1])!
        text = value
    }
    var chosen:String {String(format:"%02d:%02d",hour,minute)}
    func apply() -> Bool {
        if active.isEmpty {return true}
        guard let val = normalize(manual ? text:chosen) else {warning="请检查时间";return false}
        if active == "开始" {event.clock=val}
        if active == "结束" {event.finish=val}
        if active == "提醒" {event.alarm=val}
        active="";warning=""
        return true
    }
    var picker:some View {
        VStack {
            Picker("",selection:Binding(get:{manual},set:{ next in
                if next {text=chosen} else if let t = normalize(text) {setTime(t)} else {warning="请检查时间";return}
                manual=next
            })){
                Text("滚动选择").tag(false);Text("手动输入").tag(true)
            }.labelsHidden().pickerStyle(.segmented).frame(width:200)
            if manual {
                TextField("09:00",text:$text).font(.title2).multilineTextAlignment(.center).frame(width:115).onSubmit{_ = apply()}
            } else {
                ZStack {
                    RoundedRectangle(cornerRadius:10).fill(accent(skin).opacity(0.16)).frame(width:185,height:30)
                    HStack { Wheel(count:24,value:$hour).frame(width:70,height:90);Text("∶");Wheel(count:60,value:$minute).frame(width:70,height:90) }
                }
            }
            HStack {
                if active == "提醒" {Button("不提醒"){event.alarm="";active=""}}
                Spacer()
                Button("取消"){active=""}
                Button("确定"){_ = apply()}
            }
        }.padding(10).background(Color.gray.opacity(0.07),in:RoundedRectangle(cornerRadius:14))
    }
    func line(_ title:String,_ value:String,_ date:Binding<String>?) -> some View {
        VStack {
            HStack {
                Text(title);Spacer()
                if let date {
                    DatePicker("",selection:Binding(get:{fmt.date(from:date.wrappedValue)!},set:{ d in
                        date.wrappedValue=key(d)
                        if event.end < event.start {event.end=event.start}
                    }),displayedComponents:.date).labelsHidden()
                }
                if date == nil || !event.clock.isEmpty || !event.finish.isEmpty {
                    Button((value.isEmpty ? (date == nil ? "不提醒":"选择时间"):value)+"  ›"){
                        if active == title {active=""} else {setTime(value);manual=false;active=title}
                    }.buttonStyle(.plain).foregroundColor(.secondary)
                }
            }.frame(height:32)
            if active == title {picker}
        }
    }
    func save(){
        guard apply() else {return}
        event.name=event.name.trimmingCharacters(in:.whitespacesAndNewlines)
        guard !event.name.isEmpty,event.end >= event.start,
            event.start != event.end || event.finish.isEmpty || event.clock <= event.finish else {warning="请检查名称和起止时间";return}
        if store.save(event){store.focus=fmt.date(from:event.start)!;dismiss()}
    }
    var body:some View {
        VStack(spacing:12) {
            HStack{
                Button("取消"){dismiss()};Spacer()
                Text(store.rows.contains(where:{$0.id == event.id}) || !event.source.isEmpty ? "编辑日程":"新建日程").font(.headline)
                Spacer();Button("保存",action:save).buttonStyle(.borderedProminent)
            }
            VStack(alignment:.leading){
                TextField("事件名称",text:$event.name).font(.title2.bold())
                TextField("事件描述",text:$event.note,axis:.vertical).lineLimit(2...5)
            }.textFieldStyle(.plain).padding().background(.white,in:RoundedRectangle(cornerRadius:16))
            VStack {
                Toggle("全天",isOn:Binding(get:{event.clock.isEmpty && event.finish.isEmpty},set:{ all in
                    active="";event.clock=all ? "":"09:00";event.finish=all ? "":"10:00"
                })).toggleStyle(.switch)
                Divider()
                line("开始",event.clock,$event.start)
                line("结束",event.finish,$event.end)
            }.padding().background(.white,in:RoundedRectangle(cornerRadius:16))
            VStack {
                line("提醒",event.alarm,nil)
                if event.source.isEmpty {
                    DisclosureGroup("更多设置"){
                        Picker("重复周期",selection:$event.cycle){ForEach(cycles,id:\.self){Text($0)}}
                    }
                }
            }.padding().background(.white,in:RoundedRectangle(cornerRadius:16))
            if !warning.isEmpty {Text(warning).foregroundColor(.red)}
        }.animation(calendarMotion(motion,skin),value:active).padding(18).frame(width:420)
        .background(Color(white:0.96)).onExitCommand {if active.isEmpty {dismiss()} else {active=""}}
    }
}
