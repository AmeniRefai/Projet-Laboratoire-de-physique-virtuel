using UnityEngine;
using System.Collections.Generic;

public class PouringController : MonoBehaviour
{
    public GameObject dropPrefab; 
    public Transform dropPosition;
    private List<GameObject> createdDrops = new List<GameObject>();
    public void CreateDrop()   //تنشئ القطرة باستعمال Instantiate()
    {
        GameObject drop = Instantiate(
        dropPrefab,
        dropPosition.position,  
        dropPosition.rotation
    );

    createdDrops.Add(drop); //تسجّل كل قطرة أنشأناها 
    }

    public void ClearDrops()   //تحذف القطرات باستعمال Destroy()
{
    foreach (GameObject drop in createdDrops)
    {
        if (drop != null)
        {
            Destroy(drop);
        }
    }

    createdDrops.Clear();   //تفرّغ القائمة بعد الحذف
}
}