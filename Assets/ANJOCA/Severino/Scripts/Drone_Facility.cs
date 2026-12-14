using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

public class Drone_Facility : MonoBehaviour
{
    [SerializeField] public GameObject dronePrefab;
    public List<GameObject> drones = new List<GameObject>();
    /**** CARLOS ****/
    // drones vivos ao mesmo tempo, no máximo (antes estava escrito 3 no código e este campo não era usado)
    public int maxDrones = 4;
    // segundos entre cada drone novo (30 = 2 por minuto; antes estava escrito 60 no código)
    public float intervaloSpawn = 30f;
    /****************/
    private GameObject drone;
    public List<GameObject> patrolPoints = new List<GameObject>();
    // relógio: segundos desde o último drone que nasceu
    public float droneSpawnTimer;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        drone = Instantiate(dronePrefab, patrolPoints[0].transform.position, Quaternion.identity);
        drones.Add(drone);

        EnemyDrone droneScript = drone.GetComponent<EnemyDrone>();

        if (droneScript != null)
        {
            droneScript.walkPoints = patrolPoints.ToArray();
        }
    }

    // Update is called once per frame
    void Update()
    {
        droneSpawnTimer += Time.deltaTime;

        /**** CARLOS ****/
        // com o máximo no ar o relógio continua a contar: quando um é abatido, o substituto nasce logo
        // (se já passou o intervalo desde o último)
        if (droneSpawnTimer >= intervaloSpawn)
        {
            // RESPAWN: com o GestorRespawn, um drone abatido não é apagado, fica escondido (desligado): também conta como perdido
            drones.RemoveAll(d => d == null || !d.activeSelf);
            if (drones.Count < maxDrones)
        /****************/
            {
                drone = Instantiate(dronePrefab, patrolPoints[0].transform.position, Quaternion.identity);
                drones.Add(drone);

                EnemyDrone droneScript = drone.GetComponent<EnemyDrone>();

                if (droneScript != null)
                {
                    droneScript.walkPoints = patrolPoints.ToArray();
                }
                droneSpawnTimer = 0f;
            }
        }
    }
}
