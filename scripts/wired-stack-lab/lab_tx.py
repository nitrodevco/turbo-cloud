"""The furni of the transaction scenarios: a lamp per stack that offers a contract, and the two triggers that hear how it ended."""
from lab import *
place.extend([["A", "lamp_armas", 12, 11], ["B", "lamp_armas", 14, 11], ["C", "lamp_armas", 16, 11],
    ["CP", "wf_contract_payment", 22, 11], ["CT", "wf_contract_trade", 22, 9], ["CR", "wf_contract_reward", 24, 9],
    ["TA", "wf_trg_click_furni", 12, 13], ["EA", "wf_act_init_transaction", 12, 13],
    ["TB", "wf_trg_click_furni", 14, 13], ["XB", "wf_act_cancel_transaction", 14, 13],
    ["TC", "wf_trg_click_furni", 16, 13], ["XC", "wf_act_cancel_transaction", 16, 13], ["EC", "wf_act_init_transaction", 16, 13],
    ["TK", "wf_trg_transaction_complete", 18, 13], ["KT", "wf_xtra_text_output_variable", 18, 13], ["KD", "wf_xtra_text_output_variable", 18, 13], ["KW", "wf_xtra_text_output_variable", 18, 13], ["MK", "wf_act_show_message", 18, 13],
    ["TF", "wf_trg_transaction_fail", 20, 13], ["FR", "wf_xtra_text_output_variable", 20, 13], ["MF", "wf_act_show_message", 20, 13]])
CONTRACTS = ["CP", "CT", "CR"]
def common():
    trg("TA", "A"); trg("TB", "B"); trg("TC", "C")
    save("UpdateTrigger", "TK", stuff=CONTRACTS, fs=[100]); save("UpdateTrigger", "TF", stuff=CONTRACTS, fs=[100])
    for key, name, var in (("KT", "t", "multiplier"), ("KD", "d", "deposit.furni_count"), ("KW", "w", "withdrawal.furni_count")):
        save("UpdateAddon", key, [0, -20, 0], name, fs=[100], us=[0], v=["=@event.transaction_complete." + var])
    save("UpdateAddon", "FR", [0, -20, 0], "r", fs=[100], us=[0], v=["=@event.transaction_failed.reason"])
    msg("MK", "done x$(t) in $(d) out $(w)"); msg("MF", "failed $(r)")
PAYMENT, TRADE, REWARD = 0, 1, 2
def contract(key, kind, give, get): steps.append(["contract", key, kind, give, get, 1])
def init(contract_, key="EA", mode=0, n=1, timeout=0, chests=("CH",)):
    save("UpdateAction", key, [mode, n, 0, -20, 1 if timeout else 0, timeout or 300], "", chests, [0], [100, 101, 200], [0, 200], ["0"], [contract_] if contract_ else [])
def me(): steps.append(["readu", "self"])
INTERNAL = ["@transaction.in_trade", "@transaction.contract_id", "@transaction.state", "@transaction.can_accept", "@transaction.current_multiplier", "@event.transaction_complete.multiplier", "@event.transaction_complete.deposit.furni_count", "@event.transaction_complete.withdrawal.furni_count", "@event.transaction_failed.reason", "~chest.available_amount"]
CHEST = {"CH": "<id of the furni chest>"}
