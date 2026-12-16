import SwiftUI
import AppKit
import UserNotifications

struct WidgetFace:View {
    @ObservedObject var store:Store
    @AppStorage("skin") var skin = 0
    @AppStorage("widget") var widget = 0
    @AppStorage("motion") var motion = 1
    var body:some View {
        let list = store.events(Date())
        let done = list.filter{$0.status == 1}.count
        let fraction = Double(done)/Double(max(1,list.count))
        let art = widget == 0 ? skin : widget-1
        return ZStack {
            Circle().fill(.white.opacity(0.95))
            if art > 0, let image = NSImage(named:"progress\(art)") {
                Image(nsImage:image).resizable().scaledToFit().opacity(0.22)
                Image(nsImage:image).resizable().scaledToFit().mask(alignment:.bottom){Rectangle().frame(height:58*fraction)}
                Text("\(done)/\(list.count)").font(.caption.bold()).padding(2).background(.white,in:Capsule()).offset(y:20)
            } else {
                let segments = max(1,min(60,list.count))
                ForEach(0..<segments,id:\.self){ i in
                    let start = Double(i)/Double(segments)
                    let end = start+0.90/Double(segments)
                    Circle().trim(from:start,to:end).stroke(Color.gray.opacity(0.2),lineWidth:4)
                    Circle().trim(from:start,to:max(start,min(end,fraction))).stroke(accent(skin),lineWidth:4)
                }.rotationEffect(.degrees(-90))
                Text("\(done)/\(list.count)").font(.headline).minimumScaleFactor(0.55)
            }
        }.foregroundColor(.black).frame(width:58,height:58).padding(5).animation(calendarMotion(motion,skin),value:fraction)
    }
}
struct TodayList:View {
    @ObservedObject var store:Store
    let open:()->Void
    var body:some View {
        VStack(alignment:.leading){
            Text("今天").font(.headline)
            let items = store.events(Date())
            if items.isEmpty { Text("暂无日程") }
            ScrollView {
                ForEach(items){ item in
                    HStack {
                        Button { store.change(item,item.status == 1 ? 0:1) } label:{Image(systemName:item.status == 1 ? "checkmark.circle.fill":"circle")}
                        Button(item.name){open();store.selected=item}.lineLimit(1)
                        Spacer()
                        Text(item.clock).foregroundColor(.secondary)
                    }.padding(.vertical,5).buttonStyle(.plain)
                }
            }.frame(height:min(260,CGFloat(items.count)*34))
            Button("更多",action:open).frame(maxWidth:.infinity)
        }.padding(15).frame(width:280)
    }
}
final class BallView:NSHostingView<WidgetFace>{
    var pinned = false
    var moved = false
    var origin = NSPoint.zero
    var start = NSPoint.zero
    var toggle:(()->Void)?
    override var acceptsFirstResponder:Bool {true}
    override func acceptsFirstMouse(for event:NSEvent?) -> Bool {true}
    override func updateTrackingAreas(){
        super.updateTrackingAreas()
        trackingAreas.forEach{removeTrackingArea($0)}
        addTrackingArea(NSTrackingArea(rect:bounds,options:[.mouseEnteredAndExited,.activeAlways,.inVisibleRect],owner:self))
    }
    func dock(_ hide:Bool){
        guard let w = window,let f = w.screen?.visibleFrame else{return}
        let left = w.frame.midX < f.midX
        let x = left ? f.minX+(hide ? -53:3) : f.maxX-(hide ? 15:71)
        var pos = w.frame.origin
        pos.x=x
        pos.y=max(f.minY,min(f.maxY-68,pos.y))
        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion ? 0:0.18
            w.animator().setFrameOrigin(pos)
        }
    }
    override func mouseEntered(with event:NSEvent){if pinned {dock(false)}}
    override func mouseExited(with event:NSEvent){if pinned && NSEvent.pressedMouseButtons == 0 {dock(true)}}
    override func mouseDown(with event:NSEvent){start=NSEvent.mouseLocation;origin=window!.frame.origin;moved=false}
    override func mouseDragged(with event:NSEvent){
        let delta=NSEvent.mouseLocation
        if hypot(delta.x-start.x,delta.y-start.y)>3 {moved=true}
        if moved {window?.setFrameOrigin(NSPoint(x:origin.x+delta.x-start.x,y:origin.y+delta.y-start.y))}
    }
    override func mouseUp(with event:NSEvent){
        if !moved {toggle?();return}
        guard let w=window,let f=w.screen?.visibleFrame else{return}
        pinned=w.frame.minX < f.minX+14 || w.frame.maxX > f.maxX-14
        if pinned {dock(true)}
    }
}
final class Delegate:NSObject,NSApplicationDelegate,UNUserNotificationCenterDelegate {
    let store=Store()
    let status=NSStatusBar.system.statusItem(withLength:NSStatusItem.variableLength)
    let pop=NSPopover()
    var window:NSWindow!
    var panel:NSPanel!
    var lastDay=key(Date())
    func applicationDidFinishLaunching(_ notification:Notification){
        let smoke = CommandLine.arguments.contains("--smoke")
        if !smoke {
            let center = UNUserNotificationCenter.current()
            center.delegate = self
            center.requestAuthorization(options:[.alert,.sound]) { granted,_ in
                if granted { DispatchQueue.main.async { self.store.reminders() } }
            }
        }
        window=NSWindow(contentRect:NSRect(x:0,y:0,width:900,height:735),styleMask:[.titled,.closable,.miniaturizable,.resizable],backing:.buffered,defer:false)
        window.title="可划"
        window.isReleasedWhenClosed=false
        window.contentView=NSHostingView(rootView:Planner(store:store))
        window.setContentSize(NSSize(width:900,height:710))
        window.center()
        window.setFrameAutosaveName("Calendar")
        status.button?.image=NSImage(systemSymbolName:"calendar",accessibilityDescription:"可划")
        let menu=NSMenu()
        for (name,action) in [("打开日历",#selector(show)),("显示挂件",#selector(reset)),("退出可划",#selector(quit))] {
            let item=menu.addItem(withTitle:name,action:action,keyEquivalent:"")
            item.target=self
        }
        status.menu=menu
        let bar=NSMenu()
        let appItem=NSMenuItem()
        bar.addItem(appItem);appItem.submenu=menu.copy() as? NSMenu
        let edit=NSMenu(title:"编辑")
        for (title,sel,k) in [("撤销","undo:","z"),("剪切","cut:","x"),("复制","copy:","c"),("粘贴","paste:","v"),("全选","selectAll:","a")]{
            edit.addItem(withTitle:title,action:NSSelectorFromString(sel),keyEquivalent:k)
        }
        let entry=NSMenuItem()
        bar.addItem(entry);entry.submenu=edit
        NSApp.mainMenu=bar
        panel=NSPanel(contentRect:NSRect(x:0,y:0,width:68,height:68),styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        panel.isOpaque=false;panel.backgroundColor = .clear;panel.level = .floating
        panel.hidesOnDeactivate=false;panel.collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary]
        let ball=BallView(rootView:WidgetFace(store:store))
        panel.contentView=ball
        pop.behavior = .transient
        pop.contentViewController=NSHostingController(rootView:TodayList(store:store){self.show()})
        ball.toggle = { [weak self,weak ball] in
            guard let self,let ball else{return}
            if self.pop.isShown {self.pop.performClose(nil)} else {
                self.pop.show(relativeTo:ball.bounds,of:ball,preferredEdge:.minX)
            }
        }
        reset();show()
        if smoke {
            DispatchQueue.main.asyncAfter(deadline:.now()+1) {
                self.window.displayIfNeeded()
                precondition(self.window.isVisible && self.panel.isVisible)
                precondition(self.window.contentView!.bounds.width >= 680)
                print("calendar window and floating panel ready")
                NSApp.terminate(nil)
            }
        }
        Timer.scheduledTimer(withTimeInterval:2,repeats:true){ _ in
            self.store.poll()
            if self.lastDay != key(Date()){self.lastDay=key(Date());self.store.reload()}
        }
    }
    @objc func reset(){
        let f=NSScreen.main!.visibleFrame
        panel.setFrameOrigin(NSPoint(x:f.maxX-76,y:f.midY))
        panel.orderFrontRegardless()
        if let face=panel.contentView as? BallView {face.pinned=true;face.dock(true)}
    }
    @objc func show(){pop.performClose(nil);window.makeKeyAndOrderFront(nil);NSApp.activate(ignoringOtherApps:true)}
    @objc func quit(){NSApp.terminate(nil)}
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool)->Bool {show();return true}
    func userNotificationCenter(_ center:UNUserNotificationCenter,willPresent notification:UNNotification,withCompletionHandler completionHandler:@escaping (UNNotificationPresentationOptions)->Void){completionHandler([.banner,.sound])}
}
if CommandLine.arguments.contains("--test"){
    let store=Store()
    precondition(normalize("9")=="09:00" && normalize("930")=="09:30" && normalize("2560")==nil)
    let day=fmt.date(from:"2026-12-16")!
    let item=Event(name:"测试",start:key(day),end:key(shift(day,1)),cycle:"每周")
    precondition(store.save(item))
    precondition(store.events(shift(day,8)).count==1)
    store.change(store.events(day)[0],1)
    precondition(store.events(day)[0].status==1 && store.events(shift(day,7))[0].status==0)
    print("calendar test passed")
} else if CommandLine.arguments.contains("--check-import"){
    let store=Store()
    precondition(store.rows.contains{$0.name=="MCP-test" && $0.clock=="09:30"})
    print("MCP import passed")
} else {
    let app=NSApplication.shared
    let delegate=Delegate()
    app.setActivationPolicy(.regular)
    app.delegate=delegate
    app.run()
}
