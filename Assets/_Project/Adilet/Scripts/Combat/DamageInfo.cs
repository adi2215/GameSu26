using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Всё, что нужно знать о полученном ударе.
    /// </summary>
    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly GameObject Source;   // кто нанёс урон (может быть null)
        public readonly Team SourceTeam;
        public readonly Vector3 HitPoint;    // точка попадания в мировых координатах
        public readonly Vector3 Direction;   // направление удара (от атакующего к цели), нормализовано

        public DamageInfo(float amount, GameObject source, Team sourceTeam, Vector3 hitPoint, Vector3 direction)
        {
            Amount = amount;
            Source = source;
            SourceTeam = sourceTeam;
            HitPoint = hitPoint;
            Direction = direction;
        }
    }
}
