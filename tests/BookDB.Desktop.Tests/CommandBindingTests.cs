using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BookDB.Desktop.Shell;
using BookDB.TestSupport;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// A <c>[RelayCommand]</c> nothing names is dead surface: no view binds it and no code runs it. A command is
/// live when its name appears in an <c>.axaml</c> file or in code, comments aside. The <c>.cs</c> half is not
/// optional: some commands are run only from code, by a behavior, the app's start-up or the view model itself,
/// and an AXAML-only search would call them dead. The source tree is read, not the generated code, and the
/// attributed method is named without the suffix, so the property's own name appears only where it is used.
/// </summary>
public class CommandBindingTests
{
    private static readonly Regex CommentLine = new(@"^\s*//.*$", RegexOptions.Multiline);

    [Fact]
    public void EveryRelayCommand_IsNamedByAViewOrByCode()
    {
        var sources = ReadSources();
        var unreferenced = new List<string>();

        foreach (var type in typeof(MainWindowViewModel).Assembly.GetTypes())
        {
            var commands = type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(property => typeof(IRelayCommand).IsAssignableFrom(property.PropertyType));

            foreach (var command in commands)
            {
                var pattern = new Regex(@"\b" + Regex.Escape(command.Name) + @"\b");
                if (!sources.Any(pattern.IsMatch))
                    unreferenced.Add($"{type.Name}.{command.Name}");
            }
        }

        Assert.True(unreferenced.Count == 0,
            "These commands are named by no .axaml and by no code: " +
            string.Join(", ", unreferenced.OrderBy(name => name, StringComparer.Ordinal)));
    }

    private static List<string> ReadSources()
    {
        var root = Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop");
        return SourceFiles.Under(root)
            .Where(path => path.EndsWith(".axaml", StringComparison.Ordinal) || path.EndsWith(".cs", StringComparison.Ordinal))
            .Select(path => CommentLine.Replace(File.ReadAllText(path), string.Empty))
            .ToList();
    }
}
