using System;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;

namespace ZoppaPaths.Services
{
    internal static class PathRegistration
    {
        internal static bool TryRegister(PathStore store, string path, string summary, out string message)
        {
            string full = PathStore.Normalize(path);
            if (full.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0 || !PathStore.TargetExists(full))
            {
                message = string.Format(Resources.TargetMissing, full);
                return false;
            }

            message = string.Format(store.Add(full, summary) ? Resources.TargetAdded : Resources.TargetAlreadyRegistered, full);
            return true;
        }
    }
}
