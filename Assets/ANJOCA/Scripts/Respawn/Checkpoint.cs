using UnityEngine;

// Um checkpoint dentro da base. Quando o jogador morre, o GestorRespawn fá-lo renascer
// no último checkpoint por onde passou, e os inimigos da base que morreram depois disso voltam à vida.
//
// Três maneiras de ficar ativo:
// - Entrar Na Zona: o jogador entra na caixa (Box Collider com Is Trigger). Volta a ser o checkpoint atual
//   sempre que o jogador lá passa (o "CHECKPOINT" só aparece da primeira vez).
// - Apanhar Cartao: o jogador apanha o cartão de acesso (o temCartao do InventarioPlayer). Não precisa de caixa.
// - Lider Morto: o líder morre. Não precisa de caixa.
//
// Os pontos de renascimento são objetos vazios, filhos deste, com a posição no chão (nos pés do jogador).
// A seta azul (eixo Z) de cada ponto é para onde o jogador fica virado. Usa o primeiro que for seguro.
public class Checkpoint : MonoBehaviour
{
    public enum Quando { EntrarNaZona, ApanharCartao, LiderMorto }

    [Header("Quando fica ativo")]
    public Quando quando = Quando.EntrarNaZona;
    [Tooltip("Aparece no ecrã ('CHECKPOINT' + nome) e na Console")]
    public string nome = "Checkpoint";
    [Tooltip("Só para Lider Morto. Vazio = procura o objeto com o script Lider")]
    public Enemy lider;

    [Header("Onde renasce")]
    [Tooltip("Objetos vazios no chão, por ordem de preferência. Vazio = usa os filhos deste objeto")]
    public Transform[] pontos;

    // a última vez que ficou ativo (Time.time); -1 = nunca. Os inimigos que morreram depois disto voltam à vida
    public float MomentoAtivacao { get; private set; } = -1f;
    public bool JaAtivado => MomentoAtivacao >= 0f;
    public bool TemPontos => pontos != null && pontos.Length > 0;

    InventarioPlayer inventario;
    bool tinhaLider;

    void Awake()
    {
        // sem pontos no Inspector: usa os filhos diretos
        if (!TemPontos && transform.childCount > 0)
        {
            pontos = new Transform[transform.childCount];
            for (int i = 0; i < transform.childCount; i++) pontos[i] = transform.GetChild(i);
        }
    }

    void Start()
    {
        inventario = FindFirstObjectByType<InventarioPlayer>();
        if (quando == Quando.LiderMorto && lider == null)
        {
            Lider l = FindFirstObjectByType<Lider>();
            if (l != null) lider = l.GetComponent<Enemy>();
        }
        tinhaLider = lider != null;

        if (!TemPontos) Debug.LogWarning(name + ": o checkpoint não tem pontos de renascimento (põe objetos vazios como filhos)");
        if (quando == Quando.ApanharCartao && inventario == null) Debug.LogWarning(name + ": não encontrei o InventarioPlayer");
        if (quando == Quando.LiderMorto && lider == null) Debug.LogWarning(name + ": não encontrei o líder");
    }

    void Update()
    {
        // os de evento só ficam ativos uma vez
        if (JaAtivado || quando == Quando.EntrarNaZona) return;

        if (quando == Quando.ApanharCartao && inventario != null && inventario.temCartao) Ativar();
        // o líder morreu (ou já foi apagado da cena, se não houver GestorRespawn)
        if (quando == Quando.LiderMorto && tinhaLider && (lider == null || lider.Morto)) Ativar();
    }

    void OnTriggerEnter(Collider other)
    {
        if (quando != Quando.EntrarNaZona) return;
        // só o jogador vivo (é o único com PlayerStats)
        PlayerStats p = other.GetComponentInParent<PlayerStats>();
        if (p == null || p.isDead) return;
        Ativar();
    }

    void Ativar()
    {
        GestorRespawn gestor = GestorRespawn.Instancia;
        if (gestor == null || gestor.ARenascer) return;

        bool primeiraVez = !JaAtivado;
        MomentoAtivacao = Time.time;
        gestor.DefinirCheckpoint(this, primeiraVez);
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

    // na Scene: a caixa (verde) e cada ponto de renascimento (azul, com uma linha para onde fica virado)
    void OnDrawGizmos()
    {
        BoxCollider caixa = GetComponent<BoxCollider>();
        if (caixa != null && quando == Quando.EntrarNaZona)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(caixa.center, caixa.size);
            Gizmos.matrix = Matrix4x4.identity;
        }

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
