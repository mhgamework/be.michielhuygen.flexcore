using System;
using FlexCore.Editor;

// Same operations as FlexCore > Local Packages in Unity. After link / unlink, Unity picks the change up on its next
// focus or package resolve.
const string usage = @"Usage: dotnet run --project dotnet/FlexLocalPackages -- <command>
  list <project>                 packages in the manifest: pinned or local, and which checkout has them
  link <project> <package>       use the local checkout of <package> (junction in Packages/)
  unlink <project> <package>     back to the pinned version (removes the junction only)
  restore-lock <project>         put back the committed Packages/packages-lock.json
  checkouts                      this machine's checkout folders and the packages found in them
  add-checkout <folder>          register a folder to look for packages in
  remove-checkout <folder>       unregister it";

try
{
    switch (args.Length > 0 ? args[0] : "")
    {
        case "list" when args.Length == 2:
            foreach (var row in LocalPackageSwitch.List(args[1]))
            {
                var state = row.IsLocal ? $"LOCAL  -> {row.LocalTarget}" : $"pinned {row.Pinned}";
                var checkout = row.CheckoutFolder != null && !row.IsLocal ? $"   (local: {row.CheckoutFolder})" : "";
                Console.WriteLine($"{row.Name,-50} {state}{checkout}");
            }
            if (LocalPackageSwitch.LockFileModified(args[1])) Console.WriteLine($"\n{LocalPackageSwitch.LockFile} is modified");
            return 0;
        case "link" when args.Length == 3:
            LocalPackageSwitch.Link(args[1], args[2]);
            Console.WriteLine($"{args[2]} is local");
            return 0;
        case "unlink" when args.Length == 3:
            LocalPackageSwitch.Unlink(args[1], args[2]);
            Console.WriteLine($"{args[2]} is pinned");
            return 0;
        case "restore-lock" when args.Length == 2:
            LocalPackageSwitch.RestoreLockFile(args[1]);
            return 0;
        case "checkouts" when args.Length == 1:
            var checkouts = LocalPackageSwitch.LoadCheckouts();
            Console.WriteLine(LocalPackageSwitch.CheckoutsPath());
            foreach (var c in checkouts) Console.WriteLine($"  {c}");
            foreach (var pair in LocalPackageSwitch.ScanCheckouts(checkouts)) Console.WriteLine($"    {pair.Key,-48} {pair.Value}");
            return 0;
        case "add-checkout" when args.Length == 2:
            LocalPackageSwitch.AddCheckout(args[1]);
            return 0;
        case "remove-checkout" when args.Length == 2:
            LocalPackageSwitch.RemoveCheckout(args[1]);
            return 0;
        default:
            Console.Error.WriteLine(usage);
            return 2;
    }
}
catch (Exception e) when (e is InvalidOperationException || e is FormatException || e is System.IO.IOException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
