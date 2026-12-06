using System;
using System.IO;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.Services;

namespace ZoppaPaths.Cli
{
    internal static class CliCommands
    {
        internal static ExitCode Run(PathStore store, string[] args)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "add":
                    return RunAdd(store, args);
                case "summary":
                    return RunSummary(store, args);
                case "remove":
                case "rm":
                    return RunRemove(store, args);
                case "list":
                    return RunList(store, string.Join(" ", args, 1, args.Length - 1), parenthesizeSummary: true);
                case "filter":
                case "-f":
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine(Resources.FilterRequired);
                        return ExitCode.Error;
                    }

                    return RunList(store, string.Join(" ", args, 1, args.Length - 1));
                case "help":
                case "-h":
                case "--help":
                case "/?":
                    PrintUsage();
                    return ExitCode.Success;
                default:
                    Console.Error.WriteLine(string.Format(Resources.UnknownCliCommand, args[0]));
                    PrintUsage();
                    return ExitCode.Error;
            }
        }

        private static ExitCode RunAdd(PathStore store, string[] args)
        {
            int pathIndex = 1;
            string summary = string.Empty;
            if (args.Length > 1 && string.Equals(args[1], "--summary", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length < 3 || args[2].IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
                {
                    Console.Error.WriteLine(Resources.InvalidSummary);
                    return ExitCode.Error;
                }

                summary = args[2].Trim();
                pathIndex = 3;
            }

            string path = args.Length > pathIndex
                ? string.Join(" ", args, pathIndex, args.Length - pathIndex)
                : Directory.GetCurrentDirectory();

            string message;
            if (!PathRegistration.TryRegister(store, path, summary, out message))
            {
                Console.Error.WriteLine(message);
                return ExitCode.Error;
            }

            Console.WriteLine(message);
            return ExitCode.Success;
        }

        private static ExitCode RunSummary(PathStore store, string[] args)
        {
            if (args.Length < 3 || string.IsNullOrWhiteSpace(args[2]))
            {
                Console.Error.WriteLine(Resources.SummaryUsage);
                return ExitCode.Error;
            }

            if (args[1].IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
            {
                Console.Error.WriteLine(Resources.InvalidSummary);
                return ExitCode.Error;
            }

            string path = PathStore.Normalize(string.Join(" ", args, 2, args.Length - 2));
            if (!store.SetSummary(path, args[1].Trim()))
            {
                Console.Error.WriteLine(string.Format(Resources.TargetNotRegistered, path));
                return ExitCode.Error;
            }

            Console.WriteLine(string.Format(Resources.SummaryUpdated, path));
            return ExitCode.Success;
        }

        private static ExitCode RunRemove(PathStore store, string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine(Resources.RemovalPathRequired);
                return ExitCode.Error;
            }

            string path = string.Join(" ", args, 1, args.Length - 1);
            if (store.Remove(path))
            {
                Console.WriteLine(string.Format(Resources.TargetRemoved, PathStore.Normalize(path)));
                return ExitCode.Success;
            }

            Console.Error.WriteLine(string.Format(Resources.TargetNotRegistered, PathStore.Normalize(path)));
            return ExitCode.Error;
        }

        private static ExitCode RunList(PathStore store, string filter, bool parenthesizeSummary = false)
        {
            int count = 0;
            foreach (PathEntry entry in store.Entries)
            {
                if (!entry.Matches(filter))
                {
                    continue;
                }

                string summary = string.Empty;
                if (entry.Summary.Length > 0)
                {
                    summary = parenthesizeSummary
                        ? string.Format(Resources.ListSummary, entry.Summary)
                        : "  " + entry.Summary;
                }

                string mark = PathStore.TargetExists(entry.Path)
                    ? string.Empty : Resources.MissingMarker;
                Console.WriteLine((++count).ToString().PadLeft(3) + ". " + entry.Path + summary + mark);
            }

            if (count == 0)
            {
                Console.WriteLine(Resources.NoMatchingRegistrations);
            }

            return ExitCode.Success;
        }

        private static void PrintUsage()
        {
            Console.WriteLine(Resources.HelpUsage);
        }
    }
}
