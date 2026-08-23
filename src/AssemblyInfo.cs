using System.Reflection;
using System.Resources;

// The C# compiler turns these into the Win32 version resource that Explorer
// shows on the Details tab. An executable with no version information at all
// is one of the things antivirus heuristics score against a new binary, so
// this block is not decoration.
[assembly: AssemblyTitle("Fast Audio Switch")]
[assembly: AssemblyDescription("Switches the default Windows audio output from the tray")]
[assembly: AssemblyProduct("Fast Audio Switch")]
[assembly: AssemblyCompany("Denis Matakov")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Denis Matakov")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: NeutralResourcesLanguage("en")]
