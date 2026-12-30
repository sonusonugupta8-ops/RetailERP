using System.Linq;
using System;
using System.IO;
using RetailERP.Models;
using RetailERP.Services;

static class RestaurantTests
{
    static void Check(bool value) { if (!value) throw new Exception("Restaurant check failed."); }
    public static void Run(string dir)
    {
        using var shop = new Store(Path.Combine(dir,"restaurant.db"));
        shop.Create("Restaurant","INV","Restaurant","","Owner","test-only");
        shop.Login("Owner","test-only");
        var categories=shop.MenuCategories();
        Check(categories.Count==0);
        categories.Add(new MenuCategory{Name=Store.MenuGroupName,Options=new System.Collections.Generic.List<string>{"Rice","Dal"}});
        categories.Add(new MenuCategory{Name="Food preference",Options=new System.Collections.Generic.List<string>{"Veg","Non-veg"}});
        categories.Add(new MenuCategory{Name="Food type",Options=new System.Collections.Generic.List<string>{"Home style"}});
        categories.Add(new MenuCategory {Name="Spice",Options=new System.Collections.Generic.List<string>{"Mild","Hot"}});
        shop.SaveMenuCategories(categories);
        Check(shop.MenuCategories().Single(c=>c.Name=="Spice").Options.Contains("Hot"));
        shop.AddMenuOption("Food type","Street food");
        Check(shop.MenuCategories().Find(c=>c.Name=="Food type")!.Options.Contains("Street food"));
        shop.Save(new Item { Sku="DISH", Name="Chicken tikka", Kind="Restaurant", Untracked=true, Rate=20000 });
        shop.Save(new Item { Sku="WATER", Name="Water bottle", Kind="Restaurant", Stock=5000, Cost=1000, Rate=2000 });
        Check(shop.Find("DISH").PreparedFood && !shop.Find("WATER").PreparedFood);
        Check(!shop.PurchaseProducts("Chicken").Any() && shop.PurchaseProducts("Water").Count==1);
        shop.Save(new Item{Sku="PACK",Name="Packaged juice",Kind="Restaurant",PurchasedItem=true,Untracked=true,Rate=3000});
        Check(shop.PurchaseProducts("Packaged").Count==1 && !shop.Find("PACK").PreparedFood);
        var stale=new Basket{OrderMode="Takeaway"};stale.Add(shop.Find("DISH"));
        shop.SetFoodAvailability("DISH",true);
        Check(shop.Find("DISH").SoldOut && shop.Search("Chicken").Count==0 && shop.Search("DISH").Count==0);
        Check(shop.RestaurantMenu(new Basket(),"Chicken",new System.Collections.Generic.Dictionary<string,string>(),0).Count==0);
        bool soldOutBlocked=false;
        try{shop.Post(stale);}catch(InvalidOperationException){soldOutBlocked=true;}
        Check(soldOutBlocked);
        shop.Party("Food supplier","","Supplier",0);
        bool preparedPurchaseBlocked=false;
        try{shop.Order("Food supplier","DISH",1000);}catch(InvalidOperationException){preparedPurchaseBlocked=true;}
        Check(preparedPurchaseBlocked);
        preparedPurchaseBlocked=false;
        try{shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=shop.Find("DISH"),Quantity=1000,Price=10000}},"","",0);}catch(InvalidOperationException){preparedPurchaseBlocked=true;}
        Check(preparedPurchaseBlocked);
        shop.SetFoodAvailability("DISH",false);
        Check(!shop.Find("DISH").SoldOut && shop.Search("Chicken").Count==1);
        Check(shop.Search("Chicken").Count==1);
        var rice=new Item {Sku="RICE",Name="Jeera rice",Kind="Restaurant",Untracked=true,Rate=10000};
        rice.Attributes.Add(new AttributeValue{Name=Store.MenuGroupName,Value="Rice"});
        rice.Attributes.Add(new AttributeValue{Name="Food preference",Value="Veg"});
        shop.Save(rice);
        var plain=new Item {Sku="PLAIN",Name="Plain rice",Kind="Restaurant",Untracked=true,Rate=8000};
        plain.Attributes.Add(new AttributeValue{Name=Store.MenuGroupName,Value="Rice"});
        shop.Save(plain);
        var filters=new System.Collections.Generic.Dictionary<string,string>{{Store.MenuGroupName,"Rice"}};
        Check(shop.RestaurantMenu(new Basket(),"",filters,0).Count==2);
        filters["Food preference"]="Veg";
        Check(shop.RestaurantMenu(new Basket(),"",filters,0).Single().Name=="Jeera rice");
        filters["Food preference"]="Non-veg";
        Check(shop.RestaurantMenu(new Basket(),"",filters,0).Count==0);
        var original=new Basket{OrderMode="Takeaway"};original.Add(shop.Find("RICE"));
        original=shop.Post(original);
        shop.UpdateMenuCategory("Food preference","Diet");
        Check(shop.Find("RICE").Attributes.Single(a=>a.Name=="Diet").Value=="Veg");
        shop.UpdateMenuOption("Diet","Veg","Vegetarian");
        Check(shop.Find("RICE").Attributes.Single(a=>a.Name=="Diet").Value=="Vegetarian");
        bool duplicate=false;
        try{shop.UpdateMenuOption("Diet","Vegetarian","Non-veg");}catch(InvalidOperationException){duplicate=true;}
        Check(duplicate && shop.Find("RICE").Attributes.Single(a=>a.Name=="Diet").Value=="Vegetarian");
        shop.UpdateMenuOption(Store.MenuGroupName,"Rice",null);
        Check(!shop.Find("RICE").Attributes.Any(a=>a.Name==Store.MenuGroupName));
        Check(original.Lines[0].Product.Attributes.Single(a=>a.Name==Store.MenuGroupName).Value=="Rice");
        shop.DeleteMenuCategory(Store.MenuGroupName);
        Check(!shop.MenuCategories().Any(c=>c.Name==Store.MenuGroupName));
        shop.DeleteMenuCategory("Diet");
        Check(!shop.Find("RICE").Attributes.Any(a=>a.Name=="Diet"));
        var order=new Basket { OrderMode="Dine-in", Table="1" };
        order.Add(shop.Find("DISH")); order.Add(shop.Find("WATER"));
        shop.SaveRestaurantTable("","Patio");
        shop.SaveRestaurantTable("Patio","Garden");
        Check(shop.RestaurantTables().Contains("Garden"));
        shop.DeleteRestaurantTable("Garden");
        Check(!shop.RestaurantTables().Contains("Garden"));
        shop.Draft(order,"Held");
        var moved=shop.ChangeRestaurantTable(order,"1","5");
        Check(moved.Id==order.Id && moved.Lines.Count==order.Lines.Count && shop.Resume(order.Id)!.Table=="5");
        Check(!shop.TableOccupied("1") && shop.TableOccupied("5"));
        order=shop.ChangeRestaurantTable(moved,"5","1");
        bool deleteBlocked=false;
        try {shop.DeleteRestaurantTable("1");}catch(InvalidOperationException){deleteBlocked=true;}
        Check(deleteBlocked);
        var other=new Basket { OrderMode="Dine-in", Table="1" };
        bool blocked=false;
        try { shop.Draft(other); } catch(InvalidOperationException) { blocked=true; }
        Check(blocked);
        order=shop.MergeRestaurantTables(order,new[]{"1","2","3"});
        Check(shop.TableOccupied("2") && shop.TableOccupied("3"));
        Check(shop.Resume(order.Id)!.TableNames().Count()==3);
        bool mergeBlocked=false;
        try{shop.Draft(new Basket{OrderMode="Dine-in",Table="2"});}catch(InvalidOperationException){mergeBlocked=true;}
        Check(mergeBlocked);
        mergeBlocked=false;
        try{shop.DeleteRestaurantTable("2");}catch(InvalidOperationException){mergeBlocked=true;}
        Check(mergeBlocked);
        var separate=new Basket{OrderMode="Dine-in",Table="4",Discount=100};separate.Add(shop.Find("DISH"));shop.Draft(separate,"Held");
        order=shop.MergeRestaurantTables(order,new[]{"1","2","3","4"});
        Check(order.TableNames().Contains("4") && shop.Resume(separate.Id)==null && order.Discount==100 &&
            order.Lines.Single(l=>l.Product.Sku=="DISH").Qty==2000);
        order=shop.MergeRestaurantTables(order,new[]{"1","2"});
        Check(!shop.TableOccupied("3") && shop.TableOccupied("2"));
        Check(shop.RestaurantTables(true).Count==0);
        shop.SaveRestaurantTable("","101",true);
        shop.SaveRestaurantTable("101","1",true);
        Check(shop.RestaurantTables(true).Contains("1"));
        var room=new Basket{OrderMode="Room",Table="1"};room.Add(shop.Find("DISH"));
        shop.Draft(room,"Held");
        shop.SaveRestaurantTable("","102",true);
        var shifted=shop.ChangeRestaurantTable(room,"1","102",true);
        Check(shifted.Id==room.Id && shifted.Lines.Single().Product.Sku=="DISH" && shop.Resume(room.Id)!.Table=="102");
        Check(!shop.TableOccupied("1",true) && shop.TableOccupied("102",true) && shop.TableOccupied("1"));
        room=shop.ChangeRestaurantTable(shifted,"102","1",true);
        shop.DeleteRestaurantTable("102",true);
        Check(shop.TableOccupied("1",true) && shop.TableOccupied("1"));
        bool roomBlocked=false;
        try{shop.Draft(new Basket{OrderMode="Room",Table="1"});}catch(InvalidOperationException){roomBlocked=true;}
        Check(roomBlocked);
        roomBlocked=false;
        try{shop.DeleteRestaurantTable("1",true);}catch(InvalidOperationException){roomBlocked=true;}
        Check(roomBlocked);
        roomBlocked=false;
        try{shop.SaveRestaurantTable("1","102",true);}catch(InvalidOperationException){roomBlocked=true;}
        Check(roomBlocked);
        shop.SaveRestaurantTable("","102",true);
        var otherRoom=new Basket{OrderMode="Room",Table="102",Discount=150};otherRoom.Add(shop.Find("DISH"));shop.Draft(otherRoom,"Held");
        room=shop.MergeRestaurantTables(room,new[]{"1","102"});
        Check(shop.Resume(otherRoom.Id)==null && shop.Resume(room.Id)!.TableNames().Contains("102"));
        Check(room.Lines.Single().Qty==2000 && room.Discount==150 && shop.TableOccupied("102",true));
        var roomBill=shop.Post(room);
        Check(roomBill.TableLabel()=="Rooms 1 + 102" && !shop.TableOccupied("102",true));
        shop.DeleteRestaurantTable("102",true);
        Check(roomBill.OrderMode=="Room" && roomBill.Table=="1" && !shop.TableOccupied("1",true));
        shop.DeleteRestaurantTable("1",true);
        Check(shop.RestaurantTables(true).Count==0 && shop.TableOccupied("1"));
        order=shop.Post(order);
        Check(order.TableLabel()=="Tables 1 + 2" && !shop.TableOccupied("1") && !shop.TableOccupied("2"));
        Check(shop.Find("WATER").Stock==4000 && shop.Find("DISH").Stock==0);
        var takeaway=new Basket {OrderMode="Takeaway"}; takeaway.Add(shop.Find("DISH"));
        shop.Post(takeaway);
        shop.Draft(other);
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=shop.Find("WATER"),Quantity=2000,Price=1000}},"SUP-1",Store.Today,0);
        Check(shop.Find("WATER").Stock==6000);
        var purchasedSale=new Basket{OrderMode="Takeaway"};purchasedSale.Add(shop.Find("WATER"));purchasedSale.Add(shop.Find("PACK"));
        shop.Post(purchasedSale);
        Check(shop.Find("WATER").Stock==5000 && shop.Find("PACK").Stock==0);
        shop.Save(new Item{Sku="BOTTLE",Name="New bottle",Kind="Restaurant",PurchasedItem=true,Untracked=false,Unit="bottle",Rate=2500});
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=shop.Find("BOTTLE"),Quantity=2000,Price=1000,Batch="LOT-1"}},"SUP-2",Store.Today,0);
        var lot=shop.PurchaseProducts("New bottle").Single(p=>p.Batch=="LOT-1");
        Check(lot.Stock==2000 && lot.Expiry=="" && shop.Find("BOTTLE").Stock==0);
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=shop.Find("BOTTLE"),Quantity=1000,Price=1000,Batch="LOT-1"}},"SUP-3",Store.Today,0);
        Check(shop.Find(lot.Sku).Stock==3000 && shop.PurchaseProducts("New bottle").Count(p=>p.Batch=="LOT-1")==1);
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=shop.Find("BOTTLE"),Quantity=1000,Price=1000}},"SUP-4",Store.Today,0);
        Check(shop.Find("BOTTLE").Stock==1000 && shop.Find("BOTTLE").Batch=="");
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=lot,Quantity=1000,Price=1500,SellingRate=3500,Batch="LOT-1"}},"SUP-5",Store.Today,0);
        Check(shop.Find(lot.Sku).Cost==1000 && shop.PurchaseProducts("New bottle").Any(p=>p.Cost==1500));
        var groupCart=new Basket{OrderMode="Takeaway"};
        var pricedBatch=shop.PurchaseProducts("New bottle").Single(p=>p.Cost==1500);
        Check(shop.Find(lot.Sku).Rate==2500 && pricedBatch.Rate==3500);
        var choices=shop.RestaurantBatches(groupCart,lot);
        var inventory=shop.InventoryGroups("New bottle",0,0).Single();
        Check(shop.PurchaseProductGroups("New bottle").Single().Count==3 && shop.PurchaseProductGroups(pricedBatch.Sku).Single()[0].Sku==pricedBatch.Sku);
        Check(inventory.Count==3 && inventory.Sum(item=>item.Stock)==5000 && inventory.Single(item=>item.Batch=="").Stock==1000);
        Check(choices.Count==3 && choices.Single(p=>p.Sku==pricedBatch.Sku).Rate==3500);
        groupCart.Add(choices.Single(p=>p.Sku==pricedBatch.Sku));
        Check(groupCart.Lines.Single().Rate==3500 && shop.RestaurantBatches(groupCart,lot).All(p=>p.Sku!=pricedBatch.Sku));
        Item NextBottle()=>shop.RestaurantMenu(groupCart,"New bottle",new System.Collections.Generic.Dictionary<string,string>(),0).Single();
        for(int i=0;i<4;i++)groupCart.Add(NextBottle());
        Check(groupCart.Lines.Sum(l=>l.Qty)==5000);
        Check(shop.RestaurantBatches(groupCart,lot).Count==0 && shop.InvoiceSearch(groupCart,"New bottle").Count==0);
        Check(shop.InvoiceSearch(groupCart,"BOTTLE").Count==0);
        Check(shop.RestaurantMenu(groupCart,"New bottle",new System.Collections.Generic.Dictionary<string,string>(),0).Count==0);
        shop.Post(groupCart);
        Check(shop.InvoiceSearch(new Basket(),"BOTTLE").Count==0);
        shop.Purchase("Food supplier",new[]{new PurchaseLine{Product=pricedBatch,Quantity=1000,Price=1500,SellingRate=3500,Mrp=4000,Batch="LOT-1"}},"SUP-MRP",Store.Today,0);
        var mrpLot=shop.RestaurantBatches(new Basket(),pricedBatch).Single();
        Check(mrpLot.Mrp==4000 && mrpLot.Rate==3500 && shop.Find(pricedBatch.Sku).Mrp==0);
        var receivedLine=new[]{new PurchaseLine{Product=mrpLot,Quantity=1000,Price=mrpLot.Cost,Batch=mrpLot.Batch}};
        shop.Purchase("Food supplier",receivedLine,"",Store.Today,500,true);
        Check(shop.Find(mrpLot.Sku).Stock==2000 && shop.One("select invoice from receipts order by id desc limit 1")=="");
        shop.Purchase("Food supplier",receivedLine,"PENDING-1","",0,false);
        Check(shop.Find(mrpLot.Sku).Stock==2000 && shop.One("select received from orders order by id desc limit 1")=="0");
        Check(shop.Reconcile()=="Balanced");
        Console.WriteLine("Restaurant availability, purchase exclusion, optional stock, merged tables, rooms and takeaway passed");
    }
}
