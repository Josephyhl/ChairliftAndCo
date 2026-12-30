namespace ChairliftCo.Core.Languages
{
    /// <summary>The Chinese for the names the game gives to lifts and buildings. A name the player has typed is never looked at.</summary>
    static class ChineseNames
    {
        /// <summary>Those that come with a resort.</summary>
        internal static readonly string[] Given =
        {
            "Starter Double", "起步双人缆车",
            "Base Lodge", "山脚大厅",
            "Base Lot", "山脚停车场",
            "Summit Express", "山顶高速缆车",
            "West Ridge Quad", "西岭四人缆车",
            "Schoolhouse Double", "学堂双人缆车",
            "Meadow Double", "草甸双人缆车",
            "Base", "山脚",
        };

        /// <summary>Those that are counted: "Lift 3", "Restaurant 2".</summary>
        internal static readonly string[] Numbered =
        {
            "Lift", "{0}号缆车",
            "Lodge", "{0}号大厅",
            "Ticket office", "{0}号售票处",
            "Rental shop", "{0}号雪具店",
            "Restaurant", "{0}号餐厅",
            "Parking lot", "{0}号停车场",
        };

        /// <summary>The first names of guests, in the order of the English ones (<see cref="Guests.GuestNames"/>): the same guest has the same name in both languages.</summary>
        internal static readonly string[] First =
        {
            "阿尔玛", "安德斯", "阿努克", "伊芙", "阿洛", "阿斯特丽德", "巴兹尔", "比娅", "布鲁诺", "卡门", "克莉奥", "达莉娅", "德斯蒙德", "多特", "埃达", "埃利奥",
            "埃梅卡", "恩佐", "费伊", "菲利克斯", "弗恩", "芬恩", "芙蕾雅", "格斯", "哈娜", "雨果", "艾达", "伊玛尼", "伊内斯", "艾丽丝", "伊沃", "约纳斯",
            "琼", "凯", "琪莉", "拉斯", "莉娜", "利奥", "琳", "洛特", "梅布尔", "马利克", "玛拉", "马洛", "梅", "米洛", "米娜", "娜迪娅",
            "尼科", "尼尔斯", "努尔", "奥黛特", "奥尔加", "奥马尔", "奥蒂斯", "帕斯", "皮娅", "奎因", "拉法", "雷米", "罗莎", "鲁内", "萨米", "萨斯基亚",
            "塞尔玛", "斯文", "塔拉", "特奥", "蒂尔达", "乌玛", "薇拉", "维戈", "旺达", "韦斯", "亚拉", "由纪", "扎迪", "芝诺",
        };

        /// <summary>The last names, in the order of the English ones: those that joke about winter do so in Chinese too.</summary>
        internal static readonly string[] Last =
        {
            "阿尔派", "埃弗里", "班克斯", "卑尔根", "白桦", "巨石", "布鲁克", "刻滑", "寒意", "雪檐", "雪堆", "立刃", "跟头", "费尔", "雪花",
            "小雪", "寒霜", "林间", "黑尔", "希尔", "霍尔特", "冰冰", "基尔", "小丘", "莱克", "落叶松", "木屋", "伦德", "雪包", "莫斯", "诺斯",
            "奥克斯", "群峰", "青松", "犁式", "普尔", "粉雪", "山脊", "雾凇", "罗威", "肖", "斯莱特", "冻雨", "斜坡", "斯诺登", "云杉", "陡坡",
            "斯通", "萨默斯", "冰湖", "融雪", "雪橇", "韦尔", "打蜡", "韦斯特", "温特斯", "伍德",
        };
    }
}
