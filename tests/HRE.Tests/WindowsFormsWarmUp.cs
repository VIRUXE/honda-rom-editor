using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace HRE.Tests;

/// <summary>
/// What Windows Forms makes once for the whole process, made before the tests run side by side.
/// The text of a menu's shortcut keys comes from one converter that every thread shares, and it
/// fills its table of key names the first time it is asked, without a lock: two tests that built a
/// window at the same moment both filled it, and one of them failed with "An item with the same key
/// has already been added".
/// </summary>
internal static class WindowsFormsWarmUp {
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "The test assembly is loaded only by the test runner, which needs this done before any test starts.")]
    internal static void FillTheKeyNames() =>
        // As a menu item asks for it, in the culture of the interface.
        _ = TypeDescriptor.GetConverter(typeof(Keys)).ConvertToString(null, CultureInfo.CurrentUICulture, Keys.Control | Keys.Shift | Keys.O);
}
