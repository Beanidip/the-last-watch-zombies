using Vintagestory.API.Common;

namespace SeventhNightZombies;

// Right-click once to apply the emergency stabilizer. The server owns the
// infection state; refused uses never consume the item.
public class ItemBitterPoultice : Item
{
    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel,
        EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handHandling)
    {
        handHandling = EnumHandHandling.PreventDefault;
        if (!firstEvent || byEntity.World.Side != EnumAppSide.Server || slot.Empty) return;
        if (byEntity is not EntityPlayer player) return;
        if (api.ModLoader.GetModSystem<SeventhNightSystem>()?.TryUseStabilizer(player) == true)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
        }
    }
}
