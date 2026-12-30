"""The naked truth: body, eyes, hair, brows and lashes from MPFB, with its default rig."""
import glob, os
import bpy
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.locationservice import LocationService
from bl_ext.user_default.mpfb.services.targetservice import TargetService


def asset(kind, name, ending):
    found = glob.glob(os.path.join(LocationService.get_user_data(), kind, name, "*" + ending))
    if not found:
        raise SystemExit(f"no {kind} called '{name}'")
    return found[0]


def make(recipe):
    years = recipe["age"]
    macro = TargetService.get_default_macro_info_dict()
    macro.update(gender=0.0 if recipe["woman"] else 1.0, age=0.5 + (years - 25) / 130 if years > 25 else 0.1875 + (years - 10) / 48,
                 muscle=recipe["muscle"], weight=recipe["weight"], proportions=0.62, height=0.5, cupsize=recipe["bust"], firmness=0.6)
    macro["race"] = recipe["race"]
    human = HumanService.create_human(macro_detail_dict=macro)
    for target, value in recipe["face"].items():
        path = TargetService.target_full_path(target)
        if not path:
            raise SystemExit(f"no face target called '{target}'")
        TargetService.load_target(human, path, weight=value, name=target)
    rig = HumanService.add_builtin_rig(human, "default")
    parts = {"eyes": HumanService.add_mhclo_asset(asset("eyes", "high-poly", ".mhclo"), human, "Eyes", subdiv_levels=0)}
    parts["teeth"] = HumanService.add_mhclo_asset(asset("teeth", "teeth_base", ".mhclo"), human, "Teeth", subdiv_levels=0)
    parts["brows"] = HumanService.add_mhclo_asset(asset("eyebrows", recipe["brows"], ".mhclo"), human, "Eyebrows", subdiv_levels=0)
    parts["lashes"] = HumanService.add_mhclo_asset(asset("eyelashes", "eyelashes01", ".mhclo"), human, "Eyelashes", subdiv_levels=0)
    if recipe["hair"]:
        parts["hair"] = HumanService.add_mhclo_asset(asset("hair", recipe["hair"], ".mhclo"), human, "Hair", subdiv_levels=0)
    if recipe["shoes"]:
        parts["shoes"] = HumanService.add_mhclo_asset(asset("clothes", recipe["shoes"], ".mhclo"), human, "Clothes", subdiv_levels=0)
    # Turn all shape keys into plain geometry. Everything has its final shape now.
    for thing in [human, *parts.values()]:
        if thing.data.shape_keys:
            TargetService.bake_targets(thing)
        for modifier in list(thing.modifiers):
            if modifier.type in ("MASK", "SUBSURF"):
                thing.modifiers.remove(modifier)
    return human, rig, parts
