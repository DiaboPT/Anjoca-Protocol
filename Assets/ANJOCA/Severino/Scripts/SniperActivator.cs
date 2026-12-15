using UnityEngine;

public class SniperActivator : MonoBehaviour
{
    private bool playerInRange = false;
    private Sniper sniper;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        sniper = gameObject.GetComponent<Sniper>();
        sniper.enabled = playerInRange;
    }

    // Update is called once per frame
    void Update()
    {
        sniper.enabled = playerInRange;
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
