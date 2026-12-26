import Foundation

/// The name of the program, in both languages.
let appName = "Lectsave"

/// The language of the interface. It follows macOS until the user picks one: Turkish on a Turkish Mac and English
/// everywhere else. Both versions of a text stand side by side where it is used.
enum Language: String {
    case english = "en", turkish = "tr"

    private(set) static var current = Bundle.main.preferredLocalizations.first == "tr" ? turkish : english

    /// macOS reads the same setting at the next start, for the menus and its permission questions.
    static func change(to language: Language) {
        current = language
        UserDefaults.standard.set([language.rawValue], forKey: "AppleLanguages")
    }
}

func T(_ english: String, _ turkish: String) -> String { Language.current == .turkish ? turkish : english }

/// Something went wrong, in words for the user.
struct Problem: LocalizedError {
    let errorDescription: String?
    init(_ text: String) { errorDescription = text }
}
