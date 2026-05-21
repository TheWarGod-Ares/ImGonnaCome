using BlackMagicAPI.Modules.Spells;
using UnityEngine;

namespace ImGonnaCome
{
    public class ImGonnaComeData : SpellData
    {
        public override string Name     => "Im Gonna Come";
        public override float  Cooldown => 20f;
        public override Color  GlowColor => Color.white;

        public override string[] SubNames => new string[]
        {
            "I'm Gonna Come",
            "Im Gonna Come",
            "Gonna Come",
            "White Missile",
            "Come",
        };

        public override bool CanSpawnInTeamChest => true;
        public override bool DebugForceSpawn     => false;
    }
}
