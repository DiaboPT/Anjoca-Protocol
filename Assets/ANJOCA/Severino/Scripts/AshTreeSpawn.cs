using UnityEditor.ShaderGraph.Internal;
using UnityEngine;

public class AshTreeSpawn : MonoBehaviour
{
    [SerializeField] public GameObject ash_tree;
    [SerializeField] private Transform parentGroup;
    public GameObject minX, maxX, minZ, maxZ;
    public int treeNum;
    public bool outerRing;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        float rMinX = minX.transform.position.x, rMaxX = maxX.transform.position.x;
        float rMinZ = minZ.transform.position.z, rMaxZ = maxZ.transform.position.z;
        if (outerRing) SpawnOuterRing(rMinX, rMinZ, rMaxX, rMaxZ);
        for (int i = 0; i < treeNum; i++)
        {
            Vector3 spawn_pos = new Vector3(Random.Range(rMinX + 1f, rMaxX - 1f), 0, Random.Range(rMinZ + 1f, rMaxZ - 1f));
            Instantiate(ash_tree, spawn_pos, Quaternion.identity, parentGroup);
        }
        CreateColliders(rMinX, rMaxX, rMinZ, rMaxZ);
    }
    void SpawnOuterRing(float sMinX, float sMinZ, float sMaxX, float sMaxZ)
    {
        for (float z = minZ.transform.position.z; z <= maxZ.transform.position.z;)
        {
            Vector3 spawn_pos = new Vector3(Random.Range(sMinX - 2f, sMinX + 2f), 0, z);
            Instantiate(ash_tree, spawn_pos, Quaternion.identity, parentGroup);
            spawn_pos = new Vector3(Random.Range(sMaxX - 2f, sMaxX + 2f), 0, z);
            Instantiate(ash_tree, spawn_pos, Quaternion.identity, parentGroup);
            float move = Random.Range(1f, 2f);
            z += move;
        }
        for (float x = minX.transform.position.x; x < maxX.transform.position.x;)
        {
            Vector3 spawn_pos = new Vector3(x, 0, Random.Range(sMinZ - 2f, sMinZ + 2f));
            Instantiate(ash_tree, spawn_pos, Quaternion.identity, parentGroup);
            spawn_pos = new Vector3(x, 0, Random.Range(sMaxZ - 2f, sMaxZ + 2f));
            Instantiate(ash_tree, spawn_pos, Quaternion.identity, parentGroup);
            float move = Random.Range(1f, 2f);
            x += move;
        }
    }

    void CreateColliders(float minX, float maxX, float minZ, float maxZ)
    {
        BoxCollider box = gameObject.AddComponent<BoxCollider>();

        box.center = new Vector3((minX + maxX) / 2f, 5f, (minZ + maxZ) / 2f);
        box.center = transform.InverseTransformPoint(box.center);

        box.size = new Vector3(maxX - minX, 10f, maxZ - minZ);
    }
}