using UnityEngine;
using System.Collections.Generic;

public class ItemManager : MonoBehaviour
{
    // 1. 定義所有道具種類
    public enum ItemType
    {
        None,
        MakeHeavy,       // 讓對手球變重
        ChangeTerrain,   // 改變地形
        BallFloat,       // 球漂浮
        BallDisplace,    // 落地後位移
        HatTrick,        // 帽子戲法
        InvertControl    // 上下左右顛倒
    }

    [Header("【背包系統】")]
    [SerializeField] private List<ItemType> myInventory = new List<ItemType>(); // 玩家擁有的道具清單
    [SerializeField] private int maxInventorySize = 10; // 背包容量上限

    [Header("【回合狀態鎖】")]
    public bool isMyTurn = false; // 目前是否為自己的回合（測試時可在面板手動勾選）

    /// <summary>
    /// 【功能一：獲得道具】球滾進道具箱時呼叫
    /// </summary>
    public void EarnRandomItem()
    {
        if (myInventory.Count >= maxInventorySize)
        {
            Debug.Log("<color=yellow>【道具系統】背包已滿，無法獲得新道具！</color>");
            return;
        }

        // 隨機抽一個道具（排除 None）
        ItemType randomItem = (ItemType)Random.Range(1, System.Enum.GetValues(typeof(ItemType)).Length);
        myInventory.Add(randomItem);

        Debug.Log($"<color=green>【道具系統】獲得道具：【{randomItem}】！目前背包數量：{myInventory.Count}/{maxInventorySize}</color>");
    }

    /// <summary>
    /// 【功能二：使用道具】在想要的時機主動呼叫（未來對接手勢）
    /// </summary>
    /// <param name="itemIndex">要使用背包裡第幾個位置的道具 (0, 1, 2)</param>
    public void UseItemFromInventory(int itemIndex)
    {
        if (!isMyTurn)
        {
            Debug.LogWarning("【道具系統】目前是對手的回合，你無法使用道具！");
            return;
        }

        if (itemIndex < 0 || itemIndex >= myInventory.Count)
        {
            Debug.LogWarning("【道具系統】選擇的背包位置沒有道具！");
            return;
        }

        ItemType itemToUse = myInventory[itemIndex];
        Debug.Log($"<color=cyan>【道具系統】成功使用道具：【{itemToUse}】！</color>");

        // 使用後將道具從背包中移除
        myInventory.RemoveAt(itemIndex);
    }
}
