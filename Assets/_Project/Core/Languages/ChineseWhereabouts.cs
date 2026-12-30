namespace ChairliftCo.Core.Languages
{
    /// <summary>Where guests are and where they are going, and the boards at the lifts.</summary>
    static class ChineseWhereabouts
    {
        internal static readonly string[] Pairs =
        {
            // Where a guest is and where it is going
            "expected at {0}", "预计{0}到",
            "the base", "山脚",
            "gone", "已离开",
            "home", "回家",
            "gone at {0}: {1}", "{0}离开：{1}",
            "queueing for {0} ({1} of {2})", "在排{0}（第{1}个，共{2}人）",
            "queueing for {0} ({1} of {2}; joined {3})", "在排{0}（第{1}个，共{2}人；{3}开始排）",
            "riding {0} (cabin {1})", "正坐{0}（{1}号吊厢）",
            "riding {0} (chair {1})", "正坐{0}（{1}号吊椅）",
            "eating at {0}", "在{0}吃饭",
            "in line for a meal at {0}", "在{0}排队吃饭",
            "back to the slopes", "回去接着滑",
            "in line for a ticket at {0} ({1} waiting)", "在{0}排队买票（{1}人在等）",
            "buying a ticket at {0} ({1} waiting)", "在{0}买票（{1}人在等）",
            "the rental desk or the slopes", "去租雪具，或者直接上雪道",
            "in line for rental gear at {0} ({1} waiting)", "在{0}排队租雪具（{1}人在等）",
            "being fitted at {0} ({1} waiting)", "在{0}试穿雪具（{1}人在等）",
            "the slopes", "上雪道",
            "skiing a run ({0:0} % of {1:0} m)", "正在滑（全程{1:0}米，已滑{0:0}%）",
            "walking home ({0:0} m to go)", "正走回山脚（还有{0:0}米）",
            "skiing home ({0:0} m to go)", "正滑回山脚（还有{0:0}米）",
            "walking to {0} ({1:0} m to go)", "正走向{0}（还有{1:0}米）",
            "skiing to {0} ({1:0} m to go)", "正滑向{0}（还有{1:0}米）",
            "{0} queue", "去排{0}",

            // The boards at the lifts
            "Wait < 1 min", "等候不到 1 分钟",
            "Wait ~{0} min", "等候约{0}分钟",
            "Wait {0}", "等候{0}",
        };
    }
}
