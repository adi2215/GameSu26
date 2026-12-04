namespace Isatay
{
    /// <summary>
    /// Сцена этажа 3 и флаг бесшовного прибытия: лифт этажа 2 (Floor02Lift) ставит ArrivingByLift перед тем,
    /// как догрузить сцену, — тогда Floor03Boot не включает свою героиню/камеру/HUD (их привезёт лифт).
    /// Для билда сцену Isatay_Floor03 нужно добавить в Build Settings (путь .unity работает только в редакторе).
    /// </summary>
    public static class Floor03Link
    {
        public const string ScenePath = "Assets/_Project/Isatay/Scenes/Isatay_Floor03.unity";
        public const string SceneName = "Isatay_Floor03";

        /// <summary>Высота пола этажа 3 (этаж 2 — 100.3). Лифт поднимается ровно сюда.</summary>
        public const float FloorY = 175f;

        public static bool ArrivingByLift;
    }
}
