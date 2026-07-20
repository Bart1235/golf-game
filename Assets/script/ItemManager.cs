using UnityEngine;
using System.Collections.Generic;

public class ItemManager : MonoBehaviour
{
    // 1. ｩwｸqｩﾒｦｳｹDｨ羲ﾘﾃ
    public enum ItemType
    {
        None,
        MakeHeavy,       // ﾅｹ・箚yﾅﾜｭｫ
        ChangeTerrain,   // ｧ・ﾜｦaｧﾎ
        BallFloat,       // ｲyｺ}ｯB
        BallDisplace,    // ｸｨｦaｫ皋・ｾ
        HatTrick,        // ｴU､lﾀｸｪk
        InvertControl    // ､W､U･ｪ･kﾄAｭﾋ
    }

    [Header("｡iｭI･]ｨtｲﾎ｡j")]
    [SerializeField] private List<ItemType> myInventory = new List<ItemType>(); // ｪｱｮaｾﾖｦｳｪｺｹDｨ羇Mｳ・
    [SerializeField] private int maxInventorySize = 10; // ｭI･]ｮeｶq､Wｭｭ

    [Header("｡iｦ^ｦXｪｬｺAﾂ遙j")]
    public bool isMyTurn = false; // ･ﾘｫeｬOｧ_ｬｰｦﾛ､vｪｺｦ^ｦX｡]ｴ弴ﾕｮﾉ･iｦbｭｱｪO､箍ﾊ､ﾄｿ・^

    /// <summary>
    /// ｡i･\ｯ爨@｡GﾀoｹDｨ罍jｲyｺuｶiｹDｨ羶cｮﾉｩI･s
    /// </summary>
    public void EarnRandomItem()
    {
        if (myInventory.Count >= maxInventorySize)
        {
            Debug.Log("<color=yellow>｡iｹDｨ罟tｲﾎ｡jｭI･]､wｺ｡｡AｵLｪkﾀoｷsｹDｨ罍I</color>");
            return;
        }

        // ﾀHｾ筅@ｭﾓｹDｨ罍]ｱﾆｰ｣ None｡^
        ItemType randomItem = (ItemType)Random.Range(1, System.Enum.GetValues(typeof(ItemType)).Length);
        myInventory.Add(randomItem);

        Debug.Log($"<color=green>｡iｹDｨ罟tｲﾎ｡jﾀoｹDｨ罍G｡i{randomItem}｡j｡I･ﾘｫeｭI･]ｼﾆｶq｡G{myInventory.Count}/{maxInventorySize}</color>");
    }

    /// <summary>
    /// ｡i･\ｯ爨G｡Gｨﾏ･ﾎｹDｨ罍jｦbｷQｭnｪｺｮﾉｾDｰﾊｩI･s｡]･ｼｨﾓｹ・ｵ､筝ﾕ｡^
    /// </summary>
    /// <param name="itemIndex">ｭnｨﾏ･ﾎｭI･]ｸﾌｲﾄｴXｭﾓｦ・mｪｺｹDｨ・(0, 1, 2)</param>
    public void UseItemFromInventory(int itemIndex)
    {
        if (!isMyTurn)
        {
            Debug.LogWarning("｡iｹDｨ罟tｲﾎ｡j･ﾘｫeｬOｹ・筱ｺｦ^ｦX｡AｧAｵLｪkｨﾏ･ﾎｹDｨ罍I");
            return;
        }

        if (itemIndex < 0 || itemIndex >= myInventory.Count)
        {
            Debug.LogWarning("｡iｹDｨ罟tｲﾎ｡jｿ・ﾜｪｺｭI･]ｦ・mｨSｦｳｹDｨ罍I");
            return;
        }

        ItemType itemToUse = myInventory[itemIndex];
        //Debug.Log($"<color=cyan>｡iｹDｨ罟tｲﾎ｡jｦｨ･\ｨﾏ･ﾎｹDｨ罍G｡i{itemToUse}｡j｡I</color>");

        // ｨﾏ･ﾎｫ盂NｹDｨ羈qｭI･]､､ｲｾｰ｣
        myInventory.RemoveAt(itemIndex);
    }
}