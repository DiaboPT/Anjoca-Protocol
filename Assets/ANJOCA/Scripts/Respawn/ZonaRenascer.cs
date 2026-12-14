using UnityEngine;

// Uma zona de renascimento fora da base. Se o jogador morrer dentro dela, o GestorRespawn
// fá-lo renascer num dos pontos desta zona (o primeiro que for seguro).
//
// - A zona são as Box Colliders deste objeto: uma ou mais, para fazer zonas em forma de L.
//   Ao começar o jogo, este script desliga-as: não travam tiros, nem a visão, nem o jogador.
//   Para saber em que zona o jogador morreu, o GestorRespawn só olha para a posição dele.
// - Se duas zonas se sobrepõem, ganha a mais pequena.
// - Os pontos de renascimento são objetos vazios, filhos deste, com a posição no chão (nos pés do jogador).
//   A seta azul (eixo Z) de cada ponto é para onde o jogador fica virado. Podem ficar fora da caixa.
public class ZonaRenascer : MonoBehaviour
{
    [Tooltip("Aparece na Console e no Estado do GestorRespawn")]
    public string nome = "Zona";

    [Tooltip("Objetos vazios no chão, por ordem de preferência. Vazio = usa os filhos deste objeto")]
    public Transform[] pontos;

    public bool TemPontos => pontos != null && pontos.Length > 0;
    // metros cúbicos das caixas todas: quando há zonas sobrepostas, ganha a de menor volume
    public float Volume { get; private set; }

    BoxCollider[] caixas = new BoxCollider[0];

    void Awake()
    {
        // sem pontos no Inspector: usa os filhos diretos
        if (!TemPontos && transform.childCount > 0)
        {
            pontos = new Transform[transform.childCount];
            for (int i = 0; i < transform.childCount; i++) pontos[i] = transform.GetChild(i);
        }

        // as caixas só servem para marcar a zona: desliga-as, para não mexerem na física do jogo
        caixas = GetComponents<BoxCollider>();
        Volume = 0f;
        foreach (BoxCollider c in caixas)
        {
            Vector3 escala = c.transform.lossyScale;
            Volume += Mathf.Abs(c.size.x * escala.x * c.size.y * escala.y * c.size.z * escala.z);
            c.enabled = false;
        }
    }

    void Start()
    {
        if (caixas.Length == 0) Debug.LogWarning(name + ": a zona de renascimento não tem nenhuma Box Collider");
        if (!TemPontos) Debug.LogWarning(name + ": a zona de renascimento não tem pontos (põe objetos vazios como filhos)");
    }

    // o ponto p (no mundo) fica dentro de alguma das caixas?
    public bool Contem(Vector3 p)
    {
        foreach (BoxCollider c in caixas)
        {
            if (c == null) continue;
            Vector3 local = c.transform.InverseTransformPoint(p) - c.center;
            Vector3 meio = c.size * 0.5f;
            if (Mathf.Abs(local.x) <= meio.x && Mathf.Abs(local.y) <= meio.y && Mathf.Abs(local.z) <= meio.z)
                return true;
        }
        return false;
    }

    // o primeiro ponto seguro; se nenhum for, o que fica mais longe dos inimigos
    public Transform MelhorPonto(GestorRespawn gestor)
    {
        Transform melhor = null;
        float melhorDistancia = float.MinValue;
        if (pontos == null) return null;
        foreach (Transform p in pontos)
        {
            if (p == null) continue;
            if (gestor.Seguro(p.position)) return p;
            float d = gestor.DistanciaAoPerigo(p.position);
            if (d > melhorDistancia)
            {
                melhorDistancia = d;
                melhor = p;
            }
        }
        return melhor;
    }

    // na Scene: as caixas (laranja) e cada ponto de renascimento (azul, com uma linha para onde fica virado)
    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        foreach (BoxCollider c in GetComponents<BoxCollider>())
        {
            Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.08f);
            Gizmos.DrawCube(c.center, c.size);
            Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(c.center, c.size);
        }
        Gizmos.matrix = Matrix4x4.identity;

        Transform[] lista = pontos;
        if (lista == null || lista.Length == 0)
        {
            lista = new Transform[transform.childCount];
            for (int i = 0; i < transform.childCount; i++) lista[i] = transform.GetChild(i);
        }
        Gizmos.color = new Color(0.3f, 0.7f, 1f);
        foreach (Transform p in lista)
        {
            if (p == null) continue;
            Vector3 centro = p.position + Vector3.up;
            Gizmos.DrawWireSphere(centro, 0.5f);           // o corpo do jogador (2 m de altura)
            Gizmos.DrawLine(p.position, p.position + Vector3.up * 2f);
            Gizmos.DrawLine(centro, centro + p.forward * 1.5f);
        }
    }
}
