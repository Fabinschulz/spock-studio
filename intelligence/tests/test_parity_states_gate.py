"""A régua dos estados de paridade: trava o que o classificador dá contra o gabarito escrito à mão (``evaluations/parity_states.py``).

O estado, a validação e a classe de evidência esperados de cada capacidade foram fixados junto com a tabela de decisão, antes de existir
classificador e antes de qualquer rodada num par de verdade (roteiro da fase 5, entrega 5.8), e moram no ``states.json`` do corpus. Travas:
* o estado, a validação e o "sustentado por" de cada capacidade saem exatamente como escritos, nos quatro cenários;
* os nove estados e as armadilhas aparecem no gabarito: se um deixar de aparecer, a régua deixou de cobrir a tabela;
* nenhuma capacidade sem par verdadeiro sai presente no destino sem declaração, além da falsa conhecida do par que casa só pela rota;
* sem fato lido nenhum estado sai validado, e os três fatos sem leitor saem como ponto cego.
"""

import unittest

import _paths  # noqa: F401

from evaluations import parity_states
from knowledge.parity import state_report, states

_SEPARATED = "fechos-que-separam"
_CORE = "nucleo-comum"
_AS_IS = "como-esta"
_DECLARED = "com-declaracoes-e-fatos"
_PERSON = "com-as-declaracoes-da-pessoa"
_NOT_READ = [state_report.BEHAVIOR_NOT_OBSERVED, state_report.DEPENDENCIES_NOT_READ, state_report.RULES_NOT_READ]


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = parity_states.run_corpus()["pairs"]

    def test_cada_capacidade_sai_com_o_estado_a_validacao_e_a_evidencia_do_gabarito(self) -> None:
        self.assertEqual({name: sorted(scenarios) for name, scenarios in self.report.items()}, {_SEPARATED: sorted([_AS_IS, _DECLARED]), _CORE: sorted([_AS_IS, _PERSON])})
        for name, scenarios in self.report.items():
            for scenario, numbers in scenarios.items():
                with self.subTest(pair=name, scenario=scenario):
                    self.assertEqual((numbers["wrong"], numbers["contestedWrong"], numbers["missingWrong"]), ([], [], []))
                    self.assertEqual(numbers["declarations"], numbers["declarationsExpected"])

    def test_o_gabarito_cobre_os_nove_estados_e_as_armadilhas(self) -> None:
        numbers = self.report[_SEPARATED][_DECLARED]

        self.assertEqual(numbers["byState"], {
            "implemented": [5, 1, 4], "partial": [1, 0, 1], "not_implemented": [1, 0, 0], "different_behavior": [1, 0, 0], "replaced": [1, 0, 1],
            "dependency_not_migrated": [1, 0, 0], "rule_not_identified": [1, 0, 0], "needs_human_validation": [2, 0, 0], "not_applicable": [1, 0, 0],
        })
        self.assertEqual(list(numbers["byState"]), list(states.STATES))
        # A declaração sobre uma capacidade que sumiu fica órfã com o lado dito, e a recusa de um par nunca proposto fica ociosa.
        self.assertEqual(numbers["orphans"], [{"legacy": "page /painel/antiga", "modern": "page /painel", "missing": ["legacy"]}])
        self.assertEqual((numbers["declarations"]["idle"], numbers["limitations"]), (1, [state_report.DECLARATIONS_ORPHANED]))

    def test_sem_declaracao_o_conflito_o_grupo_e_o_candidato_pedem_a_pessoa(self) -> None:
        numbers = self.report[_SEPARATED][_AS_IS]

        self.assertEqual((numbers["byState"]["implemented"], numbers["byState"]["needs_human_validation"], numbers["byState"]["not_implemented"]), ([7, 0, 7], [6, 0, 0], [1, 0, 0]))
        self.assertEqual(numbers["byEvidence"], {"behavior": 0, "contract": 11, "data": 0, "structure": 1, "text": 1, "declaration": 0, "rule": 0, "none": 1})
        self.assertEqual(numbers["presentWithoutTruePair"], [])

    def test_o_par_que_casa_so_pela_rota_tem_uma_falsa_conhecida_e_so_a_pessoa_a_desfaz(self) -> None:
        as_is, person = self.report[_CORE][_AS_IS], self.report[_CORE][_PERSON]

        # Fica dito, não escondido: rota igual e função diferente saem como implementado até a pessoa recusar.
        self.assertEqual(as_is["presentWithoutTruePair"], ["page /relatorios"])
        self.assertEqual((as_is["byState"]["implemented"], as_is["byState"]["not_implemented"]), ([4, 0, 4], [2, 0, 0]))
        self.assertEqual((person["byState"]["implemented"], person["byState"]["not_implemented"], person["byEvidence"]["declaration"]), ([6, 0, 6], [1, 0, 0], 4))

    def test_sem_fato_lido_nada_sai_validado_e_os_tres_fatos_sem_leitor_sao_ditos(self) -> None:
        for name, scenario in ((_SEPARATED, _AS_IS), (_CORE, _AS_IS), (_CORE, _PERSON)):
            numbers = self.report[name][scenario]
            with self.subTest(pair=name, scenario=scenario):
                self.assertEqual(sum(found[1] for found in numbers["byState"].values()), 0)
                self.assertEqual([kind for kind in _NOT_READ if kind in numbers["blindSpots"]], _NOT_READ)
        self.assertEqual([kind for kind in _NOT_READ if kind in self.report[_SEPARATED][_DECLARED]["blindSpots"]], [])


if __name__ == "__main__":
    unittest.main()
