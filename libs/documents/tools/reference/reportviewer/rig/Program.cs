using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Reporting.WinForms;
using Microsoft.Win32;

namespace ReportViewerReference
{
    /// <summary>
    /// Prints reference cases with Microsoft's ReportViewer (local mode) to PDF.
    /// Usage: ReportViewerReference.exe [--feed table|objects] [--suffix text] [case ...]
    /// Without case names it prints every cases/*.json. The folder that holds cases/ is found above the program.
    /// </summary>
    internal static class Program
    {
        private const uint FrPrivate = 0x10;
        private const string Usage = "usage: ReportViewerReference.exe [--feed table|objects] [--suffix text] [case ...]";

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int AddFontResourceEx(string name, uint flags, IntPtr reserved);

        private static int Main(string[] args)
        {
            var feed = "table";
            var suffix = string.Empty;
            var names = new List<string>();
            for (var i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--feed" || args[i] == "--suffix") && i + 1 == args.Length)
                {
                    Console.Error.WriteLine(Usage);
                    return 2;
                }

                if (args[i] == "--feed")
                {
                    feed = args[++i];
                }
                else if (args[i] == "--suffix")
                {
                    suffix = args[++i];
                }
                else
                {
                    names.Add(args[i]);
                }
            }

            if (feed != "table" && feed != "objects")
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            var root = FindRoot();
            var cases = Path.Combine(root, "cases");
            var output = Path.Combine(root, "out");
            Directory.CreateDirectory(output);

            // ReportViewer measures with GDI+, which sees only installed fonts (install-fonts.ps1), and writes the PDF
            // with GDI, which in a session older than the installation knows the font only when the process adds it.
            // With either missing it prints in a substitute font under the name of the asked one.
            using (var installed = new InstalledFontCollection())
            {
                if (!installed.Families.Any(family => family.Name == "Lato"))
                {
                    Console.Error.WriteLine("Lato is not installed: run install-fonts.ps1 first");
                    return 2;
                }
            }

            var fonts = Path.GetFullPath(Path.Combine(root, "..", "..", "..", "assets", "fonts", "lato"));
            var different = InstalledFontsDifferFrom(fonts);
            if (different != null)
            {
                Console.Error.WriteLine(different + ": run install-fonts.ps1 -Uninstall, then install-fonts.ps1");
                return 2;
            }

            foreach (var font in Directory.GetFiles(fonts, "*.ttf").OrderBy(f => f, StringComparer.Ordinal))
            {
                if (AddFontResourceEx(font, FrPrivate, IntPtr.Zero) == 0)
                {
                    Console.Error.WriteLine("font not added: " + font);
                    return 2;
                }
            }

            if (names.Count == 0)
            {
                names.AddRange(Directory.GetFiles(cases, "*.json")
                    .Select(f => Path.GetFileNameWithoutExtension(f))
                    .OrderBy(n => n, StringComparer.Ordinal));
            }

            var failed = 0;
            foreach (var name in names)
            {
                try
                {
                    if (!Print(cases, output, name, feed, suffix))
                    {
                        failed++;
                    }
                }
                catch (Exception exception)
                {
                    failed++;
                    File.WriteAllText(Path.Combine(output, name + suffix + ".log"), exception.ToString() + Environment.NewLine);
                    Console.Error.WriteLine(name + ": " + exception.GetBaseException().Message);
                }
            }

            Console.WriteLine((names.Count - failed) + " printed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        /// <summary>
        /// Compares every Lato font installed for the user or the machine (every font value whose name or file name holds
        /// "Lato") with the family's files by content: null when
        /// each installed Lato file equals one of them and each of them is installed, otherwise what differs.
        /// </summary>
        private static string InstalledFontsDifferFrom(string folder)
        {
            var own = Directory.GetFiles(folder, "*.ttf").ToDictionary(file => Hash(file), file => Path.GetFileName(file));
            var found = new HashSet<string>();
            const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";
            var windowsFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using (var fonts = hive.OpenSubKey(key))
                {
                    foreach (var name in fonts?.GetValueNames() ?? new string[0])
                    {
                        // A value belongs to the family when its name or its file name holds "Lato" (any casing), so a
                        // file installed under another value name, or a name without a space after "Lato", is compared too.
                        if (!(fonts.GetValue(name) is string file)
                            || (name.IndexOf("Lato", StringComparison.OrdinalIgnoreCase) < 0
                                && Path.GetFileName(file).IndexOf("Lato", StringComparison.OrdinalIgnoreCase) < 0))
                        {
                            continue;
                        }

                        var path = Path.IsPathRooted(file) ? file : Path.Combine(windowsFonts, file);
                        if (!File.Exists(path) || !own.TryGetValue(Hash(path), out var match))
                        {
                            return "the installed font " + name + " (" + path + ") is not one of the family's Lato files";
                        }

                        found.Add(match);
                    }
                }
            }

            var missing = own.Values.Where(name => !found.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToList();
            return missing.Count == 0 ? null : "not installed: " + string.Join(", ", missing);
        }

        private static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
            {
                return BitConverter.ToString(sha.ComputeHash(stream));
            }
        }

        private static string FindRoot()
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (folder != null && !(Directory.Exists(Path.Combine(folder.FullName, "cases")) && File.Exists(Path.Combine(folder.FullName, "measure.ps1"))))
            {
                folder = folder.Parent;
            }

            return folder?.FullName ?? throw new InvalidOperationException("cases/ and measure.ps1 not found above the program");
        }

        private static bool Print(string cases, string output, string name, string feed, string suffix)
        {
            var file = Path.Combine(cases, name + ".json");
            var json = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file, Encoding.UTF8));
            var folder = Path.GetDirectoryName(file);

            var culture = CultureInfo.GetCultureInfo((string)json["culture"]);
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;

            // A case with "fails": true pins a refusal: ReportViewer must throw, and the messages of the exception and
            // its inner exceptions are written to out/<case>.error.txt instead of a print.
            var fails = json.TryGetValue("fails", out var expected) && expected is bool flag && flag;
            var errorFile = Path.Combine(output, name + suffix + ".error.txt");
            File.Delete(errorFile);
            if (!fails)
            {
                return Render(json, folder, output, name, feed, suffix);
            }

            try
            {
                Render(json, folder, output, name, feed, suffix);
            }
            catch (Exception exception)
            {
                var messages = new List<string>();
                for (var inner = exception; inner != null; inner = inner.InnerException)
                {
                    var message = inner.Message.Replace("\r\n", "\n").Trim();
                    if (!messages.Contains(message))
                    {
                        messages.Add(message);
                    }
                }

                File.WriteAllText(errorFile, string.Join("\n", messages) + "\n");
                File.WriteAllText(Path.Combine(output, name + suffix + ".log"), exception + Environment.NewLine);
                Console.WriteLine(name + suffix + ": failed, as the case expects");
                return true;
            }

            Console.Error.WriteLine(name + suffix + ": printed, but the case expects a failure");
            return false;
        }

        private static bool Render(Dictionary<string, object> json, string folder, string output, string name, string feed, string suffix)
        {

            var report = new LocalReport();
            using (var stream = File.OpenRead(Path.Combine(folder, (string)json["report"])))
            {
                report.LoadReportDefinition(stream);
            }

            var subreports = Get(json, "subreports");
            foreach (var entry in subreports)
            {
                var subreport = (Dictionary<string, object>)entry.Value;
                using (var stream = File.OpenRead(Path.Combine(folder, (string)subreport["report"])))
                {
                    report.LoadSubreportDefinition(entry.Key, stream);
                }
            }

            report.SubreportProcessing += (sender, e) =>
            {
                if (!subreports.TryGetValue(e.ReportPath, out var subreport))
                {
                    throw new InvalidOperationException("no data for subreport " + e.ReportPath);
                }

                foreach (var dataSet in Get((Dictionary<string, object>)subreport, "dataSets"))
                {
                    e.DataSources.Add(new ReportDataSource(dataSet.Key, Data(dataSet.Key, (Dictionary<string, object>)dataSet.Value, feed)));
                }
            };

            foreach (var dataSet in Get(json, "dataSets"))
            {
                report.DataSources.Add(new ReportDataSource(dataSet.Key, Data(dataSet.Key, (Dictionary<string, object>)dataSet.Value, feed)));
            }

            var parameters = Get(json, "parameters");
            if (parameters.Count > 0)
            {
                report.SetParameters(parameters.Select(p => new ReportParameter(p.Key, (string)p.Value)));
            }

            var bytes = report.Render("PDF", null, out _, out _, out _, out _, out var warnings);
            File.WriteAllBytes(Path.Combine(output, name + suffix + ".pdf"), bytes);

            var log = new StringBuilder();
            var error = false;
            foreach (var warning in warnings ?? new Warning[0])
            {
                error |= warning.Severity == Severity.Error;
                log.AppendLine(warning.Severity + " " + warning.Code + " " + warning.ObjectType + " " + warning.ObjectName + " " + warning.Message);
            }

            File.WriteAllText(Path.Combine(output, name + suffix + ".log"), log.ToString());
            Console.WriteLine(name + suffix + ": " + bytes.Length + " bytes, " + (warnings?.Length ?? 0) + " warnings");
            return !error;
        }

        private static Dictionary<string, object> Get(Dictionary<string, object> json, string key) =>
            json.TryGetValue(key, out var value) && value != null ? (Dictionary<string, object>)value : new Dictionary<string, object>();

        private static Type FieldType(string name)
        {
            switch (name)
            {
                case "String": return typeof(string);
                case "Boolean": return typeof(bool);
                case "Int32": return typeof(int);
                case "Int64": return typeof(long);
                case "Decimal": return typeof(decimal);
                case "Double": return typeof(double);
                case "DateTime": return typeof(DateTime);
                default: throw new InvalidOperationException("unknown field type " + name);
            }
        }

        private static object Value(Type type, object value)
        {
            if (value == null)
            {
                return null;
            }

            if (type == typeof(decimal))
            {
                return decimal.Parse((string)value, NumberStyles.Number, CultureInfo.InvariantCulture);
            }

            if (type == typeof(DateTime))
            {
                return DateTime.ParseExact((string)value, new[] { "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF" }, CultureInfo.InvariantCulture, DateTimeStyles.None);
            }

            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }

        private static object Data(string name, Dictionary<string, object> dataSet, string feed)
        {
            var fields = Get(dataSet, "fields").Select(f => new KeyValuePair<string, Type>(f.Key, FieldType((string)f.Value))).ToList();
            var rows = dataSet.TryGetValue("rows", out var r) && r != null ? ((IEnumerable)r).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
            return feed == "table" ? Table(name, fields, rows) : Objects(name, fields, rows);
        }

        private static DataTable Table(string name, List<KeyValuePair<string, Type>> fields, List<Dictionary<string, object>> rows)
        {
            var table = new DataTable(name) { Locale = CultureInfo.InvariantCulture };
            foreach (var field in fields)
            {
                table.Columns.Add(field.Key, field.Value);
            }

            foreach (var row in rows)
            {
                table.Rows.Add(fields.Select(f => Value(f.Value, row[f.Key]) ?? DBNull.Value).ToArray());
            }

            return table;
        }

        /// <summary>
        /// Feeds the rows as instances of a class compiled at run time, one public property per field (a nullable
        /// value type for a value type), as a list of objects reaches the report from an application.
        /// </summary>
        private static IList Objects(string name, List<KeyValuePair<string, Type>> fields, List<Dictionary<string, object>> rows)
        {
            var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("Rows" + name), AssemblyBuilderAccess.Run);
            var type = assembly.DefineDynamicModule("Rows").DefineType("Row" + name, TypeAttributes.Public | TypeAttributes.Class);
            foreach (var field in fields)
            {
                var propertyType = field.Value.IsValueType ? typeof(Nullable<>).MakeGenericType(field.Value) : field.Value;
                var backing = type.DefineField("_" + field.Key, propertyType, FieldAttributes.Private);
                var property = type.DefineProperty(field.Key, System.Reflection.PropertyAttributes.None, propertyType, null);
                const MethodAttributes accessor = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;
                var get = type.DefineMethod("get_" + field.Key, accessor, propertyType, Type.EmptyTypes);
                var il = get.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, backing);
                il.Emit(OpCodes.Ret);
                var set = type.DefineMethod("set_" + field.Key, accessor, null, new[] { propertyType });
                il = set.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Stfld, backing);
                il.Emit(OpCodes.Ret);
                property.SetGetMethod(get);
                property.SetSetMethod(set);
            }

            var rowType = type.CreateType();
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType));
            foreach (var row in rows)
            {
                var item = Activator.CreateInstance(rowType);
                foreach (var field in fields)
                {
                    rowType.GetProperty(field.Key).SetValue(item, Value(field.Value, row[field.Key]));
                }

                list.Add(item);
            }

            return list;
        }
    }
}
