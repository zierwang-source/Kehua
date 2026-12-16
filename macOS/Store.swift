import Foundation
import SQLite3
import UserNotifications
import SwiftUI

let cal = Calendar(identifier: .gregorian)
let fmt: DateFormatter = {
    let f = DateFormatter()
    f.locale = Locale(identifier:"en_US_POSIX")
    f.dateFormat = "yyyy-MM-dd"
    return f
}()
func key(_ date:Date) -> String { fmt.string(from:date) }
func shift(_ date:Date, _ days:Int) -> Date { cal.date(byAdding:.day,value:days,to:date)! }
let cycles = ["不重复","每天","每个工作日","每周","每月","每年"]
struct Event: Codable, Identifiable {
    var id = UUID().uuidString
    var name = "", note = "", start = key(Date()), end = key(Date())
    var clock = "", finish = "", alarm = "", cycle = "不重复"
    var status = 0, done = ""
    var source = ""
    func occurrence(_ date:Date) -> Event? {
        let day = key(date)
        guard start <= day else { return nil }
        if cycle == "不重复" { return day <= end ? self : nil }
        let first = fmt.date(from:start)!
        let n = cal.dateComponents([.day],from:first,to:cal.startOfDay(for:date)).day!
        switch cycle {
        case "每个工作日": if cal.isDateInWeekend(date) { return nil }
        case "每周": if n % 7 != 0 { return nil }
        case "每月": if day.suffix(2) != start.suffix(2) { return nil }
        case "每年": if day.suffix(5) != start.suffix(5) { return nil }
        default: break
        }
        var item = self
        item.id = id + "/" + day
        item.source = id
        item.start = day
        item.end = key(shift(fmt.date(from:end)!,n))
        return item
    }
}

final class Store: ObservableObject {
    @Published var rows = [Event]()
    @Published var focus = Date()
    @Published var error = ""
    @Published var editing: Event?
    @Published var selected: Event?
    @Published var delay: Event?
    @Published var cancel: Event?
    private var db: OpaquePointer?
    private var version: Int32 = -1
    let testing = CommandLine.arguments.contains("--smoke") || CommandLine.arguments.contains("--test") || CommandLine.arguments.contains("--check-import")
    init() {
        let base = ProcessInfo.processInfo.environment["KEHUA_HOME"] ?? NSHomeDirectory()+"/Library/Application Support/Kehua"
        do { try FileManager.default.createDirectory(atPath:base,withIntermediateDirectories:true) }
        catch { self.error = error.localizedDescription; return }
        guard sqlite3_open(base+"/events.sqlite",&db) == SQLITE_OK else { error = "无法打开日历"; return }
        sqlite3_busy_timeout(db,2000)
        sqlite3_exec(db,"CREATE TABLE IF NOT EXISTS events(id TEXT PRIMARY KEY, data TEXT NOT NULL)",nil,nil,nil)
        reload()
    }
    deinit { sqlite3_close(db) }
    func reload() {
        var stmt:OpaquePointer?
        defer { sqlite3_finalize(stmt) }
        guard sqlite3_prepare_v2(db,"SELECT data FROM events",-1,&stmt,nil) == SQLITE_OK else { error = "读取日历失败"; return }
        var list = [Event]()
        while sqlite3_step(stmt) == SQLITE_ROW {
            let text = String(cString:sqlite3_column_text(stmt,0))
            do { list.append(try JSONDecoder().decode(Event.self,from:Data(text.utf8))) }
            catch { self.error = "日程格式异常"; return }
        }
        rows = list
        if !testing { reminders() }
    }
    func poll() {
        var stmt:OpaquePointer?
        defer { sqlite3_finalize(stmt) }
        if sqlite3_prepare_v2(db,"PRAGMA data_version",-1,&stmt,nil) == SQLITE_OK && sqlite3_step(stmt) == SQLITE_ROW {
            let value = sqlite3_column_int(stmt,0)
            if value != version { version = value; reload() }
        }
    }
    func events(_ day:Date) -> [Event] {
        var result = [Event]()
        for row in rows where row.status != 2 {
            if row.cycle == "不重复" {
                if let item = row.occurrence(day) { result.append(item) }
                continue
            }
            let span = cal.dateComponents([.day],from:fmt.date(from:row.start)!,to:fmt.date(from:row.end)!).day!
            for delta in 0...max(0,span) {
                if let item = row.occurrence(shift(day,-delta)), !rows.contains(where:{$0.id == item.id}) { result.append(item) }
            }
        }
        return result.sorted { ($0.clock.isEmpty ? "24:00" : $0.clock) < ($1.clock.isEmpty ? "24:00" : $1.clock) }
    }
    @discardableResult func save(_ event:Event) -> Bool {
        var item = event
        if !item.source.isEmpty { item.cycle = "不重复" }
        var stmt:OpaquePointer?
        defer { sqlite3_finalize(stmt) }
        guard let data = try? JSONEncoder().encode(item),
              sqlite3_prepare_v2(db,"INSERT OR REPLACE INTO events VALUES(?,?)",-1,&stmt,nil) == SQLITE_OK else { error = "无法保存"; return false }
        let copy = unsafeBitCast(-1,to:sqlite3_destructor_type.self)
        sqlite3_bind_text(stmt,1,item.id,-1,copy)
        sqlite3_bind_text(stmt,2,String(decoding:data,as:UTF8.self),-1,copy)
        guard sqlite3_step(stmt) == SQLITE_DONE else { error = "保存失败，请重试"; return false }
        reload()
        return true
    }
    func change(_ item:Event, _ status:Int) {
        var e = item
        e.status = status
        e.done = status == 1 ? key(Date()) : ""
        if save(e) { selected = nil }
    }
    func postpone(_ item:Event) {
        var e = item
        e.start = key(shift(fmt.date(from:e.start)!,1))
        e.end = key(shift(fmt.date(from:e.end)!,1))
        if save(e) { selected = nil; focus = fmt.date(from:e.start)! }
    }
    func reminders() {
        let center = UNUserNotificationCenter.current()
        center.removeAllPendingNotificationRequests()
        guard rows.contains(where:{!$0.alarm.isEmpty && $0.status == 0}) else { return }
        var count = 0
        for offset in 0...365 {
            let date = shift(Date(),offset)
            for item in events(date) where item.start == key(date) && !item.alarm.isEmpty && item.status == 0 {
                var parts = cal.dateComponents([.year,.month,.day],from:date)
                parts.hour = Int(item.alarm.prefix(2))
                parts.minute = Int(item.alarm.suffix(2))
                guard let when = cal.date(from:parts), when > Date() else { continue }
                let message = UNMutableNotificationContent()
                message.title = item.name
                message.body = item.note.isEmpty ? item.clock : item.note
                message.sound = .default
                let trigger = UNCalendarNotificationTrigger(dateMatching:parts,repeats:false)
                center.add(UNNotificationRequest(identifier:item.id,content:message,trigger:trigger))
                count += 1
                if count == 60 { return }
            }
        }
    }
}
