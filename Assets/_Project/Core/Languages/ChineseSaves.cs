namespace ChairliftCo.Core.Languages
{
    /// <summary>What can go wrong with a save, in sentences for the player.</summary>
    static class ChineseSaves
    {
        internal static readonly string[] Pairs =
        {
            // What can go wrong with a save
            "A game is being loaded already.", "已经在读取存档了。",
            "Another game is being loaded.", "正在读取另一个存档。",
            "There is no game to save.", "现在没有可以保存的进度。",
            "This save is not there any more.", "这个存档已经不在了。",
            "The game could not be saved ({0}). It goes on; try it again.", "没能写入存档（{0}）。游戏不受影响，可以再试一次。",
            "The game could not be saved as it is just now: {0}", "当前的进度暂时无法保存：{0}",
            "This game could not be put back together ({0}). The save is still there, unchanged.", "读取时出了问题，没能恢复这局游戏（{0}）。存档还在，没有任何改动。",
            "Something went wrong in the game itself ({0}).", "游戏内部出了错（{0}）。",
            "The disk could not be read or written. Is there enough space?", "磁盘读写失败，请检查剩余空间是否足够。",
            "The file is not there.", "文件不存在。",
            "The game may not write there. Look at the permissions of the folder.", "游戏没有写入权限，请检查这个文件夹的权限设置。",
            "There is no good save to bring back.", "没有可以恢复的完好备份。",
            "This file cannot be brought in. {0}", "无法导入这个文件。{0}",
            "This save comes from a later version of the game. Update the game to play it.", "这个存档来自较新的版本，更新游戏后才能读取。",
            "This save is damaged and cannot be read.", "这个存档已损坏，无法读取。",
            "This save is damaged. The one it replaced is still good and can be brought back.", "这个存档已损坏，但它覆盖掉的旧存档完好，可以恢复。",
            "This game cannot be played: {0}", "这个存档无法使用：{0}",
            "This is no game of Chairlift & Co. ({0})", "这不是 Chairlift & Co. 的存档（{0}）",
        };
    }
}
