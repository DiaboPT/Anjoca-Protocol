using UnityEngine;

public class BaseOptimize : MonoBehaviour
{
    [SerializeField] public GameObject baseEnemies; 
    [SerializeField] public GameObject baseGameplay;
    [SerializeField] public GameObject baseFurniture;
    private bool playerInRange = false;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        baseEnemies.SetActive(playerInRange);
        baseGameplay.SetActive(playerInRange);
        baseFurniture.SetActive(playerInRange);
    }

    private void Update()
    {
        baseEnemies.SetActive(playerInRange);
        baseGameplay.SetActive(playerInRange);
        baseFurniture.SetActive(playerInRange);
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
