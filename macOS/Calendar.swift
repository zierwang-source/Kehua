import SwiftUI
import AppKit

let skins = ["系统默认","晨雾","手账","铅笔素描","松绿线圈本","水彩","拼贴"]
let motions = ["苹果式","鸿蒙式","灵动趣味","混合","跟随主题"]
func calendarMotion(_ mode:Int,_ skin:Int) -> Animation? {
    if NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { return nil }
    switch mode == 4 ? [1,1,2,3,0,1,2][skin] : mode {
    case 0: return .easeInOut(duration:0.22)
    case 1: return .spring(response:0.36,dampingFraction:0.9)
    case 2: return .spring(response:0.38,dampingFraction:0.63)
    default: return .easeOut(duration:0.18)
    }
}
func accent(_ skin:Int) -> Color {
    let rgb = [0xff604b,0x167798,0xffbd41,0xae4030,0x235f4c,0x167a79,0xb45128][skin]
    return Color(red:Double(rgb >> 16)/255,green:Double(rgb >> 8 & 255)/255,blue:Double(rgb & 255)/255)
}
let lunarFormatter:DateFormatter = {
    let f = DateFormatter()
    f.locale = Locale(identifier:"zh_CN")
    f.calendar = Calendar(identifier:.chinese)
    f.dateFormat = "MMMM"
    return f
}()
let terms:[String:String] = {
    var map = [String:String]()
    if let url = Bundle.main.url(forResource:"almanac",withExtension:"txt"),let data = try? String(contentsOf:url) {
        for line in data.split(separator:"\n") {
            let pair = line.split(whereSeparator:{$0.isWhitespace})
            if pair.count == 2 { map[String(pair[0])] = String(pair[1]) }
        }
    }
    return map
}()
func lunar(_ d:Date) -> String {
    let n = Calendar(identifier:.chinese).component(.day,from:d)
    if let term = terms[key(d)] { return term }
    if n == 1 { return lunarFormatter.string(from:d) }
    if n % 10 == 0 { return ["","初十","二十","三十"][n/10] }
    return ["初","十","廿"][n/10]+String(Array("〇一二三四五六七八九")[n%10])
}

struct Planner: View {
    @ObservedObject var store:Store
    @AppStorage("skin") var skin = 0
    @AppStorage("motion") var motion = 1
    @AppStorage("widget") var widget = 0
    @State var period = 1
    @State var expanded = true
    @State var settings = false
    @State var hovering:Date?
    var focus:Date { store.focus }
    var dayList:[Date] {
        let first = cal.dateInterval(of:.month,for:focus)!.start
        let anchor = period == 2 ? focus : first
        let offset = cal.component(.weekday,from:anchor)-1
        let n = period == 2 ? 7 : ((cal.range(of:.day,in:.month,for:first)!.count+offset+6)/7)*7
        return (0..<n).map { shift(anchor,$0-offset) }
    }
    func step(_ amount:Int) {
        let unit:[Calendar.Component] = [.year,.month,.weekOfYear,.day]
        store.focus = cal.date(byAdding:unit[period],value:amount,to:focus)!
    }
    var header:some View {
        HStack(spacing:14) {
            Text(focus,format:period == 0 ? .dateTime.year() : .dateTime.year().month(.wide)).font(.largeTitle.bold())
            Button { step(-1) } label:{ Image(systemName:"chevron.left") }
            Button { step(1) } label:{ Image(systemName:"chevron.right") }
            Spacer()
            Button("今天"){ store.focus = Date() }
            Button { store.editing = Event(start:key(focus),end:key(focus)) } label:{Image(systemName:"plus")}.keyboardShortcut("n")
            Button { settings.toggle() } label:{ Image(systemName:"gearshape") }.popover(isPresented:$settings){
                preferences
            }
        }.controlSize(.large)
    }
    var preferences:some View {
        Form {
            Picker("界面主题",selection:$skin) { ForEach(skins.indices,id:\.self){Text(skins[$0]).tag($0)} }
            Picker("桌面挂件",selection:$widget){
                ForEach(0...8,id:\.self){ i in
                    Text(["跟随主题","分段悬浮球","云间彩虹","花开","素描帆船","拉链手账","登顶","拼图猫","三维雨水瓶"][i]).tag(i)
                }
            }
            Picker("动效风格",selection:$motion){ForEach(motions.indices,id:\.self){Text(motions[$0]).tag($0)}}
            ForEach(store.rows.filter{$0.cycle != "不重复"}) { rule in
                Button(rule.name+" · "+rule.cycle){ settings = false; store.editing = rule }
            }
        }.padding(20).frame(width:300)
    }
    var yearGrid:some View {
        LazyVGrid(columns:Array(repeating:GridItem(.flexible()),count:3),spacing:18){
            ForEach(1...12,id:\.self){ m in
                Button {
                    store.focus = cal.date(from:DateComponents(year:cal.component(.year,from:focus),month:m,day:1))!
                    period = 1
                } label:{ Text("\(m)月").font(.title2).frame(maxWidth:.infinity,minHeight:75) }
            }
        }
    }
    func cell(_ d:Date) -> some View {
        let items = store.events(d)
        let chosen = cal.isDate(d,inSameDayAs:focus)
        return VStack(spacing:2){
            Button { store.focus = d; expanded = true } label:{
                VStack(spacing:1){
                    Text(String(cal.component(.day,from:d))).font(.system(size:20,weight:.semibold))
                    Text(lunar(d)).font(.caption)
                }.frame(width:62,height:46)
                .foregroundColor(chosen ? (skin == 2 ? Color.black : .white) : (cal.isDateInToday(d) ? accent(skin) : .primary))
                .background(chosen ? accent(skin) : hovering == d ? accent(skin).opacity(0.22) : Color.clear,in:RoundedRectangle(cornerRadius:15,style:.continuous))
                .overlay(RoundedRectangle(cornerRadius:15).stroke(skin == 2 && chosen ? Color.black : .clear,lineWidth:1.5))
            }.buttonStyle(.plain).onHover{ inside in if inside { hovering = d } else if hovering == d { hovering = nil } }
            if let e = items.first {
                Button { store.selected = e } label:{
                    Text(e.name+(items.count>1 ? " +\(items.count-1)" : "")).font(.caption).lineLimit(1)
                        .frame(maxWidth:.infinity).padding(.vertical,2).background(accent(skin).opacity(0.2),in:Capsule())
                }.buttonStyle(.plain)
            } else { Color.clear.frame(height:18) }
        }.opacity(period == 1 && !cal.isDate(d,equalTo:focus,toGranularity:.month) ? 0.42 : 1)
    }
    var agenda:some View {
        VStack(alignment:.leading,spacing:10){
            Text(focus,format:.dateTime.month().day().weekday(.wide)).font(.title2.bold())
            if store.events(focus).isEmpty { Text("暂无日程").foregroundColor(.secondary) }
            ForEach(store.events(focus)){ item in
                HStack {
                    Button {store.change(item,item.status == 1 ? 0 : 1)} label:{Image(systemName:item.status == 1 ? "checkmark.circle.fill":"circle")}
                    Text(item.clock.isEmpty ? "全天":item.clock).foregroundColor(.secondary)
                    Button {store.selected = item} label:{
                        HStack { Text(item.name).strikethrough(item.status == 1); Spacer(); Image(systemName:"chevron.right") }.contentShape(Rectangle())
                    }
                }.buttonStyle(.plain).padding(13).background(Color.white.opacity(0.85),in:RoundedRectangle(cornerRadius:15))
                .contextMenu { actions(item) }
            }
        }.frame(maxWidth:.infinity,alignment:.leading)
    }
    @ViewBuilder func actions(_ e:Event) -> some View {
        Button(e.status == 1 ? "恢复未完成":"完成"){store.change(e,e.status == 1 ? 0:1)}
        if e.status == 0 && e.source.isEmpty { Button("延期一天"){store.delay = e} }
        Button("编辑"){store.selected = nil; DispatchQueue.main.async {store.editing = e}}
        Button("取消事件",role:.destructive){store.cancel = e}
    }
    var content:some View {
        VStack(spacing:12){
            if period == 0 { yearGrid }
            if period == 1 || period == 2 {
                LazyVGrid(columns:Array(repeating:GridItem(.flexible()),count:7),spacing:10){
                    ForEach(Array("日一二三四五六").map{String($0)},id:\.self){Text("周"+$0).foregroundColor(.secondary)}
                    ForEach(dayList,id:\.self){ d in cell(d) }
                }
                Button {expanded.toggle()} label:{Image(systemName:expanded ? "chevron.up":"chevron.down").frame(width:90,height:20)}.buttonStyle(.plain)
            }
            if period == 3 || (period != 0 && expanded) { agenda.transition(.move(edge:.bottom).combined(with:.opacity)) }
        }
    }
    var body:some View {
        VStack(spacing:16){
            header
            Picker("",selection:$period){ForEach(0..<4){i in Text(["年","月","周","日"][i]).tag(i)}}.labelsHidden().pickerStyle(.segmented).frame(width:310)
            ScrollView {content.id(period).padding(.horizontal,3)}
        }.padding(22).frame(minWidth:680,minHeight:530)
        .background {
            Color(white:0.96)
            if skin > 0, let img = NSImage(named:"paper\(skin)") { Image(nsImage:img).resizable() }
        }
        .animation(calendarMotion(motion,skin),value:period).animation(calendarMotion(motion,skin),value:expanded)
        .animation(calendarMotion(motion,skin),value:focus).tint(accent(skin))
        .sheet(item:$store.editing){ e in Editor(store:store,event:e) }
        .sheet(item:$store.selected){ e in
            VStack(alignment:.leading,spacing:18){
                HStack {Button("返回"){store.selected = nil};Spacer();Text("日程")}
                Text(e.name).font(.title.bold())
                if !e.note.isEmpty {Text(e.note).textSelection(.enabled)}
                Text(e.start+" "+e.clock+"  –  "+e.end+" "+e.finish)
                if !e.alarm.isEmpty {Text("提醒  "+e.alarm)}
                HStack { actions(e) }
            }.padding(24).frame(width:440).confirmation(store)
        }
        .confirmation(store)
        .alert("可划",isPresented:Binding(get:{!store.error.isEmpty},set:{_ in store.error=""})){Button("好"){} } message:{Text(store.error)}
        .environment(\.locale,Locale(identifier:"zh_CN")).preferredColorScheme(.light)
    }
}
extension View {
    func confirmation(_ store:Store) -> some View {
        let item = store.delay ?? store.cancel
        let delaying = store.delay != nil
        return alert(store.delay != nil ? "确认延期一天？":"确认取消事件？",isPresented:Binding(get:{ item != nil },set:{_ in store.delay=nil;store.cancel=nil}),presenting:item){ e in
            Button("取消",role:.cancel){}
            Button("确定"){ if delaying {store.postpone(e)} else {store.change(e,2)} }
        } message:{e in Text(e.name)}
    }
}
