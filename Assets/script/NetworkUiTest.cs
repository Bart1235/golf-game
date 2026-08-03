using UnityEngine;
using Unity.Netcode;

public class NetworkUiTest : MonoBehaviour
{
    void OnGUI()
    {
        if (!NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsServer)
        {
            if (GUI.Button(new Rect(10, 10, 120, 30), "Start Host"))
                NetworkManager.Singleton.StartHost();
            if (GUI.Button(new Rect(10, 50, 120, 30), "Start Client"))
                NetworkManager.Singleton.StartClient();
        }
    }
}