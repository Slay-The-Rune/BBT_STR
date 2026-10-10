using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>弹幕 pattern 执行体：<c>(monster, damagePerBullet)</c> 跑完整场弹场。</summary>
internal delegate Task DanmakuPatternRunner(MonsterModel monster, int damagePerBullet);
