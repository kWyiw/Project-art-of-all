namespace ProjectArtOfAll.Core.Match
{
    public enum MatchPhase
    {
        AwaitRoll = 0,
        AwaitMove = 1,
        AwaitNorma = 2,
        AwaitReward = 3,
        AwaitShop = 4,
        Finished = 5,

        /// <summary>停在事件格，等玩家在事件面板上挑一个选项（R-EVT-001）。</summary>
        AwaitEvent = 6,

        /// <summary>未知小径选项已付款，等待选择指定传送地块。</summary>
        AwaitEventTarget = 7,

        /// <summary>Home 格战斗结算完毕，等待玩家确认是否升级。</summary>
        AwaitHomeUpgrade = 8,

        /// <summary>移动已触发交战条件，等待战斗预备倒计时结束或 Skip 后再正式结算战斗。</summary>
        AwaitCombatPrep = 9
    }
}
