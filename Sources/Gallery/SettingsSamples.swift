import PadinaDesignSystem
import SwiftUI

// Settings windows with made-up settings: copy from here.
extension Sample {
    static var settings: [Sample] {
        [
            Sample("settings", 780, 560, front: true) { SettingsDemo() },
            Sample("settings-list", 780, 560, front: true) { SettingsDemo(open: "People") },
            Sample("settings-one-page", 520, 330, front: true) { PDSettings([PDSettingsPage("Harbor Settings", symbol: "gearshape") { GeneralDemo(short: true) }], selection: .constant("")) },
            Sample("settings-three-columns", 940, 560, front: true) { SettingsDemo(open: "Topics") },
            Sample("settings-states", 560, 470, front: true) { StatesDemo() },
            Sample("settings-lines", 560, 560, front: true) { LinesDemo() },
            Sample("setup-sheet", 460, 280, front: true) { StepsDemo() },
            Sample("setup-sheet-long", 560, 640, front: true) { RuleDemo() },
        ]
    }
}

/// A whole Settings window: every page a system-controlled form in the package's look.
struct SettingsDemo: View {
    @State var open = "General"
    var body: some View {
        PDSettings([
            PDSettingsPage("General", symbol: "gearshape") { GeneralDemo() },
            PDSettingsPage("People", symbol: "person.2") { PeopleDemo() },
            PDSettingsPage("Topics", symbol: "number") { TopicsDemo() },
            PDSettingsPage("Reminders", symbol: "bell") { PDPane { PDGroup { PDNothing("No reminders yet.") } } },
            PDSettingsPage("About", symbol: "info.circle") { PDPane { PDGroup { PDLine("Version") { Text("4.2") } } } },
        ], selection: $open)
    }
}

private struct GeneralDemo: View {
    var short = false
    @State private var login = true
    @State private var bar = true
    @State private var every = 60
    @State private var warn = 80
    @State private var late = 95
    @State private var server = "https://harbor.example"
    @State private var key = ""

    var body: some View {
        PDPane {
            PDGroup(caption: "Harbor keeps running when its window is closed.") {
                PDToggle("Open at Login", isOn: $login)
                PDToggle("Show in the Menu Bar", caption: "Off: open Harbor from Applications", isOn: $bar)
            }
            PDGroup("Checking") {
                PDPicker("Look for news", selection: $every) { Text("Every minute").tag(1); Text("Every hour").tag(60) }
            }
            if !short {
                PDGroup("Warnings", columns: 2) {
                    PDStepper("First", "\(warn)%", value: $warn, in: 1...98)
                    PDStepper("Last", "\(late)%", value: $late, in: 2...99)
                }
                PDGroup("Server", caption: "The key is kept in the Keychain and sent only to this server. Ask whoever runs the server for one. When the server does not answer, Harbor tries again every five minutes and says so in the panel.") {
                    PDField("Address", text: $server)
                    PDField("Key", text: $key, prompt: "optional", secret: true)
                }
                PDGroup("Notifications") {
                    PDLine("Allowed by macOS") {
                        HStack(spacing: 8) { PDPill("Allowed", symbol: "checkmark", role: .ready); Button("Send a Test") {}.pdButton(small: true, tip: "Shows one notification") }
                    }
                }
            }
        }
    }
}

/// A list with add and remove, and the options of the chosen one under it.
private struct PeopleDemo: View {
    @State private var people = ["Sam Rivers", "Noa Winter", "Print shop"]
    @State private var chosen: String? = "Sam Rivers"
    @State private var alerts = true
    @State private var place = 0

    var body: some View {
        PDPane {
            PDGroup {
                List(selection: $chosen) {
                    ForEach(people, id: \.self) { name in
                        HStack { Text(name); Spacer(); Text("2 chats").font(PDType.small).foregroundStyle(PDTheme().secondaryInk) }.pdItem(selected: name == chosen).tag(name)
                    }
                    .onMove { people.move(fromOffsets: $0, toOffset: $1) }
                }
                .pdItems(count: people.count)
                PDAddRemove(addTip: "Add Person", removeTip: "Remove Person", remove: chosen == nil ? nil : {}) { Button("From Contacts…") {}; Button("By Address…") {} }
            }
            if let chosen {
                PDGroup(caption: "Drag people to change their order in the panel.") {
                    PDLine("Name") { HStack(spacing: 8) { Text(chosen).foregroundStyle(PDTheme().secondaryInk); Button("Rename…") {}.pdButton(small: true, tip: "Give another name") } }
                    PDPicker("Show in", selection: $place) { Text("Menu Bar and Panel").tag(0); Text("Panel").tag(1) }
                    PDToggle("Notifications", isOn: $alerts)
                }
            }
        }
    }
}

/// Three columns: the pages, a list of its own, and the editor of the chosen one with its own Save. The window is about 940 wide.
private struct TopicsDemo: View {
    @State private var topic: String? = "garden"
    @State private var name = "garden"
    @State private var sound = 0
    @State private var quiet = true
    @Environment(\.pdTheme) private var theme

    var body: some View {
        HStack(spacing: 0) {
            VStack(spacing: 0) {
                List(selection: $topic) {
                    ForEach(["garden", "kitchen", "school"], id: \.self) { Text($0).pdItem(selected: $0 == topic).tag($0) }
                }
                .listStyle(.plain).scrollContentBackground(.hidden)
                PDAddRemove(addTip: "Add Topic", removeTip: "Remove Topic", add: {}, remove: {})
            }
            .background(theme.soft).clipShape(RoundedRectangle(cornerRadius: PDRadius.inner, style: .continuous))
            .frame(width: 200).padding(.leading, 20).padding(.top, 4).padding(.bottom, 18)
            VStack(spacing: 0) {
                PDPane {
                    PDGroup("Topic") {
                        PDField("Name", text: $name)
                        PDPicker("Sound", selection: $sound) { Text("Bell").tag(0); Text("None").tag(1) }
                    }
                    PDGroup("Quiet hours", caption: "Messages still arrive in the panel.") {
                        PDToggle("No pop-ups at night", isOn: $quiet)
                        PDLine("From") { HStack(spacing: 6) { Text("22:00"); Text("to").foregroundStyle(PDTheme().secondaryInk); Text("07:00") } }
                    }
                }
                PDSaveBar(problem: "Another topic has this name") {
                    Button("Revert") {}.pdButton(tip: "Back to what was saved")
                    Button("Save") {}.pdButton(.filled, tip: "Save this topic (⌘S)")
                }
            }
        }
    }
}

/// Wrong, nothing yet, off, saved.
private struct StatesDemo: View {
    @State private var key = "not-a-real-key"
    var body: some View {
        PDPane {
            PDGroup("Key") {
                PDField("Shop key", text: $key, problem: "The shop did not accept this key", secret: true, width: 180) { Button("Connect") {}.pdButton(small: true, tip: "Check the key and keep it") }
                PDLine("Status") { PDPill("Not connected", symbol: "minus.circle", role: .quiet) }
            }
            PDGroup("Orders") { PDNothing("No orders yet. Connect a shop above, or add one.", symbol: "shippingbox") { Button("Add Order…") {}.pdButton(small: true, tip: "Type an order number") } }
            PDGroup("Late orders", caption: "Connect a shop first.") { PDToggle("Tell me when one is late", isOn: .constant(false)) }.disabled(true)
            PDDone("Saved in the Keychain")
        }
    }
}

/// The lines without a ready one, and a name too long for one line.
private struct LinesDemo: View {
    @State private var size = 14.0
    @State private var mine = 1
    @State private var picked = Set(["Answered"])
    var body: some View {
        PDPane {
            PDGroup("More lines") {
                PDLine("Text size") { Slider(value: $size, in: 10...20) { Text("Text size") }.labelsHidden().frame(width: 180) }
                PDPicker("Whose", radio: true, selection: $mine) { Text("Any").tag(0); Text("Mine").tag(1); Text("Others").tag(2) }
                PDLine("Folder") { HStack(spacing: 8) { Text("~/Documents/Harbor").font(PDType.code).foregroundStyle(PDTheme().secondaryInk); Button("Choose…") {}.pdButton(small: true, tip: "Pick another folder") } }
                PDLine("Tell me again when nobody answered a question that somebody asked me during the night", caption: "Once, at nine in the morning") { Button("Edit…") {}.pdButton(small: true, tip: "Change the time") }
            }
            PDGroup("Rules") {
                PDLine("Answer the print shop", caption: "2 events · Mine · Ask first", symbol: "line.3.horizontal", strong: true) {
                    HStack(spacing: 6) {
                        Toggle("Answer the print shop", isOn: .constant(true)).labelsHidden().toggleStyle(.switch).controlSize(.mini)
                        Button("Edit…") {}.pdButton(small: true, tip: "Change this rule")
                        Button("Remove…") {}.pdButton(small: true, tip: "Delete this rule")
                    }
                }
            } trailing: { Button("Add Rule…") {}.pdButton(small: true, tip: "Make a new rule") }
            PDGroup("Events") {
                PDBlock { Checks(names: ["Asked", "Answered", "Late", "Paid", "Sent back", "Arrived"], columns: 3, picked: $picked) }
            }
        }
    }
}

private struct Checks: View {
    let names: [String], columns: Int
    @Binding var picked: Set<String>
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), alignment: .leading), count: columns), alignment: .leading, spacing: 5) {
            ForEach(names, id: \.self) { name in
                Toggle(name, isOn: Binding(get: { picked.contains(name) }, set: { if $0 { picked.insert(name) } else { picked.remove(name) } })).toggleStyle(.checkbox)
            }
        }
    }
}

private struct StepsDemo: View {
    var body: some View {
        PDSetupSheet("Connect the Print Shop", text: "Harbor asks the shop's own tool for your orders, at most every ten minutes, and never sees your password. Orders from other shops stay where they are and are not read.") {
            VStack(alignment: .leading, spacing: 6) {
                PDSetupStep(1, "Install the tool", done: true) { line("brew install print-shop") }
                PDSetupStep(2, "Sign in once, in Terminal", last: true) {
                    line("print-shop login")
                    PDProblem("The tool isn't signed in. Run print-shop login, then try again")
                }
            }
        } leading: {
            ProgressView().controlSize(.small)
        } buttons: {
            Button("Cancel") {}.pdButton(tip: "Close without connecting (Esc)")
            Button("Check and Connect") {}.pdButton(.filled, tip: "Ask the tool once, then connect (↩)")
        }
    }
    private func line(_ command: String) -> some View {
        HStack { Text(command).font(PDType.code).textSelection(.enabled); Spacer(); Button("Copy") {}.pdButton(small: true, tip: "Copy this line for Terminal").accessibilityLabel("Copy \(command)") }
    }
}

/// The densest kind of window, a rule with some thirty settings: it scrolls between its title and its buttons.
private struct RuleDemo: View {
    @State private var name = "Answer the print shop"
    @State private var events = Set(["Asked", "Late"])
    @State private var mine = 1
    @State private var from = ""
    @State private var wait = "10"
    @State private var text = "Write a short answer to {who} about {what}.\nAsk before you promise a date."
    var body: some View {
        PDSetupSheet("Edit Rule", scrolls: true) {
            PDGroup { PDField("Name", text: $name, width: 300) }
            PDGroup("Events") {
                PDBlock { Checks(names: ["Asked", "Answered", "Late", "Paid", "Sent back", "Arrived", "New order", "Cancelled", "New price", "Opened", "Closed", "Moved", "Renamed", "Shared", "Reminder"], columns: 3, picked: $events) }
            }
            PDGroup(caption: "Mine: what you started. Others: what you only follow. Empty Only from: anyone. More than one name: a comma between them, for example the shop and the person who usually answers there.") {
                PDPicker("Orders", radio: true, selection: $mine) { Text("Any").tag(0); Text("Mine").tag(1); Text("Others").tag(2) }
                PDField("Only from", text: $from, prompt: "name, name")
                PDLine("Wait before starting") {
                    HStack(spacing: 6) {
                        TextField("Wait before starting", text: $wait).labelsHidden().multilineTextAlignment(.trailing).pdField(width: 56)
                        Picker("Unit", selection: .constant(0)) { Text("minutes").tag(0); Text("hours").tag(1) }.labelsHidden()
                    }
                }
            }
            PDGroup("Text") {
                PDBlock { TextEditor(text: $text).font(PDType.code).fontDesign(.monospaced).pdField(height: 90).accessibilityLabel("Text") }
            }
        } leading: {
            Button("Try It") {}.pdButton(tip: "Runs this rule once, now")
        } buttons: {
            Button("Cancel") {}.pdButton(tip: "Close without changes (Esc)")
            Button("Save") {}.pdButton(.filled, tip: "Save this rule (↩)")
        }
    }
}
