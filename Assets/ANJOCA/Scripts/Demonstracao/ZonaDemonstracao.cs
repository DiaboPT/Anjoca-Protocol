using UnityEngine;
using UnityEngine.Video;

// Zona de demonstração. Quando o jogador entra nela pela primeira vez, o jogo pára e aparece um ecrã
// com uma ou mais páginas (título, texto e um print ou um vídeo) a mostrar uma mecânica.
// Cada página pode ter um segundo elemento (Texto 2, Imagem 2, Video 2), que aparece ao lado do primeiro.
// Cada zona só aparece uma vez. O Modo Teste (F1) ignora todas as zonas enquanto está ligado.
//
// Vai num objeto vazio com um Box Collider em Is Trigger (layer Ignore Raycast), como a ZonaAlerta.
// O ecrã é do EcraDemonstracao: se não houver nenhum na cena, a primeira zona cria-o sozinha.
// Se duas zonas calharem juntas, aparece uma e, quando fechar, aparece a outra.
//
// Opções:
//  - Id: zonas com o mesmo Id contam como a mesma demonstração (por exemplo uma à entrada de cada caminho).
//    A primeira que o jogador pisar mostra o ecrã e as outras ficam caladas. Vazio = só esta zona.
//  - Condicao: a zona só dispara depois de uma coisa acontecer (ter o cartão, o líder morto, a autodestruição ativa).
//    Uma zona posta em cima do cartão, com Tem Cartao, aparece no momento em que o jogador o apanha.
//  - Desbloquear Modulo: a zona dá um ou vários aprimoramentos ao entrar (os módulos são zonas, já não são caixas)
//    e aparece no topo do ecrã a mensagem "MÓDULO DESBLOQUEADO" (AvisoModulo), sem parar o jogo.
//    Com vários, aparece uma só mensagem, "MÓDULOS DESBLOQUEADOS", com todos.
//    Sem páginas, a zona só dá o módulo e mostra a mensagem.
// Guia: explicacoes/Zonas_Demonstracao.md

public enum CondicaoDemonstracao { Nenhuma, TemCartao, LiderMorto, AutodestruicaoAtiva }

// Flags: no Inspector, o Desbloquear Modulo é uma lista onde se escolhem vários (por exemplo Blindagem,
// Precisao e Visor Termico na mesma zona). Os valores são potências de 2 por causa disso.
[System.Flags]
public enum ModuloDemonstracao
{
   Nenhum = 0,
   Salto = 1,
   Blindagem = 2,
   Precisao = 4,
   VisorTermico = 8,
   Velocidade = 16
}

[System.Serializable]
public class PaginaDemonstracao
{
   [Tooltip("Aparece em maiúsculas, a laranja, no topo do ecrã")]
   public string titulo;

   [Tooltip("Uma ou duas frases. O que estiver entre parênteses retos, como [E] ou [Shift], fica realçado")]
   [TextArea(3, 6)] public string texto;

   [Tooltip("Print (PNG). Só aparece se não houver vídeo")]
   public Texture imagem;

   [Tooltip("Vídeo (MP4). Fica em loop enquanto a página está aberta")]
   public VideoClip video;

   [Header("Segundo elemento (opcional): fica ao lado do primeiro")]
   [Tooltip("Título por cima do segundo elemento (e o Titulo passa a ficar por cima do primeiro). Vazio = o Titulo fica a meio, por cima dos dois")]
   public string titulo2;

   [Tooltip("Texto do segundo elemento. Com dois elementos, cada texto cabe em umas 6 linhas. Vazio = o Texto fica a meio, por baixo dos dois (dois vídeos da mesma coisa)")]
   [TextArea(3, 6)] public string texto2;

   [Tooltip("Print do segundo elemento. Só aparece se não houver Video 2")]
   public Texture imagem2;

   [Tooltip("Vídeo do segundo elemento. Fica mudo, mesmo com Som Videos ligado")]
   public VideoClip video2;

   // true se o segundo elemento tem alguma coisa: a página passa a ter dois elementos lado a lado
   public bool TemSegundo
   {
      get { return !string.IsNullOrEmpty(texto2) || imagem2 != null || video2 != null; }
   }
}

[RequireComponent(typeof(BoxCollider))]
public class ZonaDemonstracao : MonoBehaviour
{
   [Tooltip("Zonas com o mesmo Id só mostram o ecrã uma vez. Vazio = só esta zona")]
   public string id = "";

   [Tooltip("A zona só dispara depois disto. Nenhuma = logo que o jogador entra")]
   public CondicaoDemonstracao condicao = CondicaoDemonstracao.Nenhuma;

   [Tooltip("Só para a condição Lider Morto: o Lider_Inimigo (o objeto com o Enemy)")]
   public Enemy lider;

   [Tooltip("Os aprimoramentos que o jogador ganha ao entrar (podes escolher vários). Aparece a mensagem MÓDULO DESBLOQUEADO")]
   public ModuloDemonstracao desbloquearModulo = ModuloDemonstracao.Nenhum;

   [Tooltip("Páginas do ecrã, por ordem")]
   public PaginaDemonstracao[] paginas;

   [Header("Estado (ver durante o Play)")]
   public bool jaUsada = false;

   // o terminal só é procurado se a condição for Autodestruicao Ativa
   private TerminalAutodestruicao terminal;
   // true se o campo Lider foi preenchido (depois de o líder ser destruído, o campo passa a "null")
   private bool temLider;

   // ao acrescentar o componente, o Box Collider fica logo em Is Trigger
   private void Reset()
   {
      BoxCollider caixa = GetComponent<BoxCollider>();
      if (caixa != null) caixa.isTrigger = true;
   }

   private void Start()
   {
      BoxCollider caixa = GetComponent<BoxCollider>();
      if (!caixa.isTrigger)
      {
         Debug.LogWarning(name + ": o Box Collider da zona de demonstração tem de estar em Is Trigger. Liguei-o agora");
         caixa.isTrigger = true;
      }

      temLider = lider != null;
      if (condicao == CondicaoDemonstracao.LiderMorto && !temLider)
         Debug.LogWarning(name + ": a condição é Lider Morto mas o campo Lider está vazio. A zona dispara logo que o jogador entra");

      if (condicao == CondicaoDemonstracao.AutodestruicaoAtiva)
      {
         terminal = FindFirstObjectByType<TerminalAutodestruicao>();
         if (terminal == null)
            Debug.LogWarning(name + ": a condição é Autodestruicao Ativa mas não há nenhum TerminalAutodestruicao na cena. A zona nunca dispara");
      }
   }

   private void OnTriggerEnter(Collider other)
   {
      Tentar(other);
   }

   // também em Stay: com uma condição, a zona dispara no momento em que ela se cumpre com o jogador lá dentro
   private void OnTriggerStay(Collider other)
   {
      Tentar(other);
   }

   private void Tentar(Collider other)
   {
      if (jaUsada) return;

      // Modo Teste ligado: as zonas não fazem nada (e continuam por usar para quando voltares ao normal)
      if (ModoTeste.Ativo) return;

      // só o jogador vivo (é o único com PlayerStats)
      PlayerStats stats = other.GetComponentInParent<PlayerStats>();
      if (stats == null || stats.isDead) return;

      if (!CondicaoCumprida(stats)) return;

      jaUsada = true;
      Desbloquear(stats);

      if (paginas == null || paginas.Length == 0) return;

      EcraDemonstracao ecra = EcraDemonstracao.Instancia;
      // outra zona com o mesmo Id já mostrou esta demonstração
      if (!string.IsNullOrEmpty(id) && !ecra.MarcarId(id)) return;

      ecra.Mostrar(this);
   }

   private bool CondicaoCumprida(PlayerStats stats)
   {
      switch (condicao)
      {
         case CondicaoDemonstracao.TemCartao:
            InventarioPlayer inventario = stats.GetComponent<InventarioPlayer>();
            return inventario != null && inventario.temCartao;

         case CondicaoDemonstracao.LiderMorto:
            if (!temLider) return true;
            // destruído (5 s depois de morrer) ou já sem vida
            return lider == null || lider.presentHealth <= 0f;

         case CondicaoDemonstracao.AutodestruicaoAtiva:
            return terminal != null && terminal.Ativado;

         default:
            return true;
      }
   }

   private void Desbloquear(PlayerStats stats)
   {
      if (desbloquearModulo == ModuloDemonstracao.Nenhum) return;

      SuitAbilities aprimoramentos = stats.GetComponent<SuitAbilities>();
      if (aprimoramentos == null) return;

      // a zona pode dar vários módulos de uma vez; "novos" guarda os que o jogador ainda não tinha
      ModuloDemonstracao novos = ModuloDemonstracao.Nenhum;
      if (Da(ModuloDemonstracao.Salto))
      {
         if (!aprimoramentos.jumpUnlocked) novos |= ModuloDemonstracao.Salto;
         aprimoramentos.jumpUnlocked = true;
      }
      if (Da(ModuloDemonstracao.Blindagem))
      {
         if (!aprimoramentos.armorUnlocked) novos |= ModuloDemonstracao.Blindagem;
         aprimoramentos.armorUnlocked = true;
      }
      if (Da(ModuloDemonstracao.Precisao))
      {
         if (!aprimoramentos.precisionUnlocked) novos |= ModuloDemonstracao.Precisao;
         aprimoramentos.precisionUnlocked = true;
      }
      if (Da(ModuloDemonstracao.VisorTermico))
      {
         if (!aprimoramentos.thermalUnlocked) novos |= ModuloDemonstracao.VisorTermico;
         aprimoramentos.thermalUnlocked = true;
      }
      if (Da(ModuloDemonstracao.Velocidade))
      {
         if (!aprimoramentos.speedUnlocked) novos |= ModuloDemonstracao.Velocidade;
         aprimoramentos.speedUnlocked = true;
      }
      Debug.Log("Apanhado: " + desbloquearModulo + " (" + name + ")");

      // uma só mensagem no ecrã (AvisoModulo) com todos os módulos que o jogador ainda não tinha
      if (novos != ModuloDemonstracao.Nenhum) AvisoModulo.MostrarModulos(novos);
   }

   // true se esta zona dá o módulo (o campo Desbloquear Modulo pode ter vários escolhidos)
   private bool Da(ModuloDemonstracao modulo)
   {
      return (desbloquearModulo & modulo) != 0;
   }

   // a caixa aparece sempre na Scene (laranja), para veres onde ficam as zonas
   private void OnDrawGizmos()
   {
      BoxCollider caixa = GetComponent<BoxCollider>();
      if (caixa == null) return;

      Gizmos.matrix = transform.localToWorldMatrix;
      Color cor = jaUsada ? new Color(0.5f, 0.5f, 0.5f) : new Color(1f, 0.55f, 0.1f);
      Gizmos.color = new Color(cor.r, cor.g, cor.b, 0.12f);
      Gizmos.DrawCube(caixa.center, caixa.size);
      Gizmos.color = cor;
      Gizmos.DrawWireCube(caixa.center, caixa.size);
   }
}
