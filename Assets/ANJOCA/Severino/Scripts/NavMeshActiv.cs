using UnityEngine;

public class NavMeshActiv : MonoBehaviour
{
    [SerializeField] public GameObject nav;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        nav.gameObject.SetActive(true);
    }
}