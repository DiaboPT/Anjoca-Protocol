using UnityEngine;

public class CameraActivator : MonoBehaviour
{
    private bool playerInRange = false;
    private CamaraVigilancia cam;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        cam = gameObject.GetComponent<CamaraVigilancia>();
        cam.enabled = playerInRange;
    }

    // Update is called once per frame
    void Update()
    {
        cam.enabled = playerInRange;
    }
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = false;
        }
    }
}
