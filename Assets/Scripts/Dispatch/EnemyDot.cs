using HangarGame.Core;
using UnityEngine;

namespace HangarGame.Dispatch
{
    public class EnemyDot
    {
        public int id;
        public string name;
        public Vector2 position;
        public DamageType attackType;
        public DamageType weakAgainst;
        public float hp = 70f;
        public float maxHp = 70f;
        public float speed = 10f;
        public float attackPower = 9f;
        public int rewardCredits = 95;
        public bool isBoss;
    }
}
