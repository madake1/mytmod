using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using madake1.Common.Quests.Definitions;
namespace madake1.Common.Shops;
internal sealed record ShopProduct(string Item,int Price);
internal sealed record ShopDefinition(string Id,Condition Unlock,IReadOnlyList<ShopProduct> Products)
{
    internal static Dictionary<string,ShopDefinition> Load(IEnumerable<DefinitionSource> sources,DefinitionReferences refs)
    {
        var result=new Dictionary<string,ShopDefinition>();
        foreach(var source in sources)
        {
            using var doc=JsonDocument.Parse(source.Json);var v=doc.RootElement;
            var p=new QuestDefinitionLoader.Parser(source.Path,refs);
            p.Shape(v,"$","$schema","id","currency","unlock","products");
            string id=p.Text(p.Required(v,"id","$"),"$.id",true);
            if(p.Text(p.Required(v,"currency","$"),"$.currency")!="coins")throw new DefinitionException(source.Path,"$.currency","only vanilla coins supported");
            var unlock=v.TryGetProperty("unlock",out var u)?p.Condition(u,"$.unlock",false):new Condition("always","",1,System.Array.Empty<Condition>());
            var products=p.Array(p.Required(v,"products","$"),"$.products",(item,path)=>
            {
                p.Shape(item,path,"item","price");
                string resource=p.Text(p.Required(item,"item",path),path+".item");
                if(!refs.Items.Contains(resource))throw new DefinitionException(source.Path,path+".item","unknown item resource");
                var price=p.Required(item,"price",path);
                if(price.ValueKind!=JsonValueKind.Number||!price.TryGetInt32(out int n)||n<1||n>100000000)throw new DefinitionException(source.Path,path+".price","expected copper price 1..100000000");
                return new ShopProduct(resource,n);
            });
            if(products.Count==0||products.Count>38||products.Select(x=>x.Item).Distinct().Count()!=products.Count)throw new DefinitionException(source.Path,"$.products","expected 1..38 unique products (reserve buyback slot)");
            if(!result.TryAdd(id,new(id,unlock,products)))throw new DefinitionException(source.Path,"$.id","duplicate shop ID");
        }
        return result;
    }
}
