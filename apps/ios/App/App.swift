import SwiftUI

@main
struct Inosense: App {
    var body: some Scene {
        WindowGroup {
            Pairing()
                .preferredColorScheme(.light)
        }
    }
}

#Preview {
    Pairing()
}
