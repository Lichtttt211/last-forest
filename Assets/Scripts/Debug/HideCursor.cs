using UnityEngine;
using UnityEngine.InputSystem;

public class SembunyikanKursor : MonoBehaviour
{
    void Start()
    {
        // Mengunci kursor di tengah layar dan menyembunyikannya saat game mulai
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        // Tekan ESC kalau mau memunculkan kursor lagi
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // Klik kiri di layar game untuk menyembunyikan kursor lagi
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}