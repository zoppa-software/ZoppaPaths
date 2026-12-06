using System;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;

namespace ZoppaPaths.Services
{
    /// <summary>
    /// CLI とピッカーで共通の登録対象の検証と結果メッセージの生成を行う。
    /// </summary>
    internal static class PathRegistration
    {
        /// <summary>
        /// 対象を正規化して検証し、有効な対象を登録する。
        /// </summary>
        /// <param name="store">登録データの保存先。</param>
        /// <param name="path">登録するファイル、フォルダー、または絶対 URI。</param>
        /// <param name="summary">新規登録時に保存する説明。</param>
        /// <param name="message">登録済みの場合を含む結果、または検証エラーの表示文。</param>
        /// <returns>登録に成功した場合または登録済みの場合は <see langword="true"/>。対象が無効な場合は <see langword="false"/>。</returns>
        internal static bool TryRegister(PathStore store, string path, string summary, out string message)
        {
            // 保存形式の列区切りや改行を含む対象は登録できない。
            string full = PathStore.Normalize(path);
            if (full.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0 || !PathStore.TargetExists(full))
            {
                message = string.Format(Resources.TargetMissing, full);
                return false;
            }

            // 重複登録は成功として扱い、結果メッセージで区別する。
            message = string.Format(store.Add(full, summary) ? Resources.TargetAdded : Resources.TargetAlreadyRegistered, full);
            return true;
        }
    }
}
