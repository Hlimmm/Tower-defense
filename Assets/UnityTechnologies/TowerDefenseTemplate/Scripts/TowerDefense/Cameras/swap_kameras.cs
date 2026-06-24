using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class swap_kamers2 : MonoBehaviour
{
    public Vector3 targetPosition = new Vector3(-56, 31, -95);
    // Клавиша, на которую нажимать
    public KeyCode teleportKey = KeyCode.K;
    void Update()
    {
        // Проверка нажатия клавиши
        if (Input.GetKeyDown(teleportKey))
        {
            TeleportCamera();
        }

        void TeleportCamera()
        {
            // Изменение позиции камеры
            transform.position = targetPosition;
            Debug.Log("Камера перемещена на: " + targetPosition);
        }
    }
}