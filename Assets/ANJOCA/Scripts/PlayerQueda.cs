using System.Collections;
using UnityEngine;

public class PlayerQueda : MonoBehaviour
{
    // a câmara do player (a arma é filha dela, por isso cai junto)
    public Transform cameraPlayer;
    // scripts a desligar ao morrer: movimento, olhar com o rato, Weapon
    public MonoBehaviour[] scriptsADesligar;
    // quanto tempo demora a cair (segundos)
    public float duracaoQueda = 0.6f;
    // quanto a câmara desce (metros)
    public float descida = 1.4f;

    private bool morto = false;

    /**** RESPAWN ****/
    // como estava tudo no momento da morte, para o Levantar() repor
    private bool[] estavamLigados;          // quais dos scripts da lista estavam ligados
    private Vector3 posCameraAntes;
    private Quaternion rotCameraAntes;
    private Coroutine queda;
    /****************/

    public void Morrer()
    {
        if (morto) return; // já caiu: não cai duas vezes
        morto = true;

        // desliga os controlos (e guarda quais estavam ligados, para o respawn os voltar a ligar)
        estavamLigados = new bool[scriptsADesligar.Length];
        for (int i = 0; i < scriptsADesligar.Length; i++)
        {
            MonoBehaviour s = scriptsADesligar[i];
            if (s == null) continue;
            estavamLigados[i] = s.enabled;
            s.enabled = false;
        }

        // desliga o Character Controller, se houver
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        posCameraAntes = cameraPlayer.localPosition;
        rotCameraAntes = cameraPlayer.localRotation;
        queda = StartCoroutine(Cair());
    }

    /**** RESPAWN ****/
    // chamado pelo GestorRespawn quando o jogador renasce: a câmara volta ao sítio
    // e os scripts que estavam ligados voltam a ligar-se
    public void Levantar()
    {
        if (!morto) return;
        morto = false;

        if (queda != null) StopCoroutine(queda);
        cameraPlayer.localPosition = posCameraAntes;
        cameraPlayer.localRotation = rotCameraAntes;

        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;

        for (int i = 0; i < scriptsADesligar.Length; i++)
        {
            MonoBehaviour s = scriptsADesligar[i];
            if (s != null && estavamLigados != null && i < estavamLigados.Length && estavamLigados[i])
                s.enabled = true;
        }
    }
    /****************/

    // tomba a câmara para trás e desce-a até ao chão
    private IEnumerator Cair()
    {
        Quaternion rotInicio = cameraPlayer.localRotation;
        Quaternion rotFim = Quaternion.Euler(-60f, 0f, 25f); // a olhar para o céu, inclinado de lado
        Vector3 posInicio = cameraPlayer.localPosition;
        Vector3 posFim = posInicio + Vector3.down * descida;

        float tempo = 0f;
        while (tempo < duracaoQueda)
        {
            tempo += Time.deltaTime;
            float t = tempo / duracaoQueda;
            t = t * t; // começa devagar e acelera, como uma queda
            cameraPlayer.localRotation = Quaternion.Slerp(rotInicio, rotFim, t);
            cameraPlayer.localPosition = Vector3.Lerp(posInicio, posFim, t);
            yield return null; // espera pelo frame seguinte
        }
    }
}
