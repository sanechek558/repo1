using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using static miniCRM.Program;

namespace miniCRM
{
    public interface IRepository<T> where T : class
    {
        IEnumerable<T> GetAll();
        T GetById(int id);
        void Add(T entity);
        Task SaveAsync();
    }
    public record Client(int Id, string Name, string Email, DateTime CreatedAt);
    public record Order(int Id, int ClientId, string Description, decimal Amount, DateOnly DueDate);
    public interface IClientRepository : IRepository<Client>
    {

    }
    public interface IOrderRepository : IRepository<Order>
    {

    }
    public interface IStorage<T>
    {
        Task SaveAsync(List<T> items);
        List<T> Load();
    }
    public interface IClientSearchStrategy
    {
        bool IsMatch(Client client);
    }
    public interface IClientReader
    {
        IEnumerable<Client> GetAllClients();
        IEnumerable<Client> FindClient(IClientSearchStrategy strategy);
    }
    public interface IClientWriter
    {
        void AddClient(Client client);
    }
    public interface IOrderReader
    {
        IEnumerable<Order> GetAllOrders();
    }
    internal class Program
    {
        static void Main(string[] args)
        {
            var crmService = CrmService.Instance;
            var notifier = new Notifier();
            var ui = new ConsoleUI(crmService, crmService);

            crmService.ClientAdded += notifier.OnClientadded;

            ReportGeneratorFactoring clientReportFactory = new ClientListReportFactory();
            ReportGeneratorFactoring ordersReportFactory = new OrderListReportFactory();

            BaseReportGenerator clientReport = clientReportFactory.CreateGenerator(crmService, crmService);
            BaseReportGenerator orderReport = ordersReportFactory.CreateGenerator(crmService, crmService);

            ui.Run(clientReport, orderReport);
        }
        public static void PrintCollection<T>(List<T> items)
        {
            if (!items.Any())
            {
                Console.WriteLine("Список пуст.");
                return;
            }
            foreach (var item in items)
            {
                Console.WriteLine(item);
            }
        }
        public static void PrintClients(List<Client> clients)
        {
            if (!clients.Any())
            {
                Console.WriteLine("Список пуст");
                return;
            }
            foreach (var client in clients)
            {
                Console.WriteLine(client);
            }
        }


    }
    public class ConsoleUI
    {
        private readonly IClientReader _clientReader;
        private readonly IClientWriter _clientWriter;
        public ConsoleUI(IClientReader clientReader, IClientWriter clientWriter)
        {
            _clientReader = clientReader;
            _clientWriter = clientWriter;
        }
        public void Run(BaseReportGenerator report1, BaseReportGenerator report2)
        {
            Console.WriteLine("Система CRM запущена");
            Console.WriteLine("Добавляем первог клиента...");
            _clientWriter.AddClient(new Client(8, "Igor", "olga@ts.com", DateTime.Now));
            Console.WriteLine("Добавляем второго клиента...");
            _clientWriter.AddClient(new Client(9, "Ivan", "olga@ts.com", DateTime.Now));
            Console.WriteLine("Добавляем третьег клиента...");
            _clientWriter.AddClient(new Client(11, "Ингнат", "olga@ts.com", DateTime.Now));

            var emailStrategy = new SearchClientByEmailStrategy("@ts.com");
            var foundByEmail = _clientReader.FindClient(emailStrategy);
            foreach(var c in foundByEmail) Console.WriteLine(c); 

            report1.Generate();

            report2.Generate();

            _clientWriter.AddClient(new Client(12, "Oleg", "oleg@real.com", DateTime.Now));

            _clientReader.FindClient(new SearchClientByIdStrategy(12));
            _clientReader.FindClient(new SearchClientByIdStrategy(12));
        }
    }
    public class JsonFileStorage<T> : IStorage<T>
    {
        private readonly string _filepath;
        public JsonFileStorage(string filepath) { _filepath = filepath; }
        public List<T> Load()
        {
            if (!File.Exists(_filepath))
            {
                return new List<T>();
            }
            string json = File.ReadAllText(_filepath);
            return JsonConvert.DeserializeObject<List<T>>(json) ?? new List<T>();
        }

        public async Task SaveAsync(List<T> items)
        {
            var json = JsonConvert.SerializeObject(items, Newtonsoft.Json.Formatting.Indented);
            await File.WriteAllTextAsync(_filepath, json);
        }
    }
    public abstract class BaseRepository<T> : IRepository<T> where T : class
    {
        protected List<T> _items;
        private readonly IStorage<T> _storage;

        protected int _nextId = 1;


        protected BaseRepository(IStorage<T> storage)
        {
            _storage = storage;
            _items = _storage.Load();

        }

        public async Task SaveAsync()
        {

            await _storage.SaveAsync(_items);
        }
        public IEnumerable<T> GetAll() => _items;
        public abstract T GetById(int id);
        public void Add(T entity) => _items.Add(entity);

    }
    public class ClientRepository : BaseRepository<Client>, IClientRepository
    {
        public ClientRepository(IStorage<Client> storage) : base(storage)
        {
            if (_items.Any())
            {
                _nextId = _items.Cast<Client>().Max(c => c.Id) + 1;
            }
        }
        public Client Add(string name, string email)
        {
            var client = new Client(_nextId++, name, email, DateTime.Now);
            _items.Add(client);
            return client;
        }
        public override Client GetById(int id)
        {
            return _items.FirstOrDefault(c => c.Id == id);
        }
    }
    public class ClientRepositoryProxy : IClientRepository
    {
        private readonly IClientRepository _realRepository;
        private Dictionary<int, Client> _cache;
        public ClientRepositoryProxy(IClientRepository realRepository)
        {
            _realRepository = realRepository;
            _cache = new Dictionary<int, Client>();
        }

        public void Add(Client entity)
        {
            _realRepository.Add(entity);
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("[Proxy]Кэш очистен для добавления новой записи");
            Console.ResetColor();
            _cache.Clear();

        }
        public IEnumerable<Client> GetAll() => _realRepository.GetAll();
        public Client GetById(int id)
        {
            if(_cache.TryGetValue(id, out var cachedClient))
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"[Proxy] Клиент с ID = {id} найден в кеше");
                Console.ResetColor();
                return cachedClient;
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[Proxy] Клиент с ID = {id} НЕ найден в кеше. Запрос к реальному репозиторию");
                Console.ResetColor();
                var client = _realRepository.GetById(id);
                if (client != null)
                {
                    _cache[id] = client;
                }
                return client;
            }
        }
        public Task SaveAsync() => _realRepository.SaveAsync();
    }
    public class OrderRepository : BaseRepository<Order>, IOrderRepository
    {
        public OrderRepository(IStorage<Order> storage) : base(storage)
        {
            if (_items.Any())
            {
                _nextId = _items.Cast<Order>().Max(o => o.Id) + 1;
            }
        }
        public Order Add(int ClientId, string Description, decimal Amount, DateOnly DueDate)
        {
            var order = new Order(_nextId, ClientId, Description, Amount, DueDate);
            _items.Add(order);
            return order;
        }
        public List<Order> GetOrdersByClientId(int clientId)
        {
            return _items.Cast<Order>().Where(o => o.ClientId == clientId).ToList();
        }
        public override Order GetById(int id)
        {
            return _items.FirstOrDefault(c => c.Id == id);
        }
    }
    public sealed class CrmService : IClientReader, IClientWriter, IOrderReader
    {

        private readonly IClientRepository _clientRepository;
        private readonly IOrderRepository _orderRepository;
        private static readonly Lazy<CrmService> lazy = new Lazy<CrmService>(() =>
        {
            var clientStorage = new JsonFileStorage<Client>("clients.json");
            var orderStorage = new JsonFileStorage<Order>("orders.json");

            var realClientRepo = new ClientRepository(clientStorage);
            var clientRepo = new ClientRepositoryProxy(realClientRepo);
            var orderRepo = new OrderRepository(orderStorage);
            return new CrmService(clientRepo, orderRepo);
        });
        public static CrmService Instance => lazy.Value;
        public event Action<Client> ClientAdded;
        private CrmService(IClientRepository clientRepository, IOrderRepository orderRepository)
        {
            Console.WriteLine("Экземплр CRM создан");
            _clientRepository = clientRepository;
            _orderRepository = orderRepository;
        }


        public void AddClient(Client client)
        {
            _clientRepository.Add(client);
            _clientRepository.SaveAsync().Wait();
            ClientAdded?.Invoke(client);
        }

        public IEnumerable<Client> GetAllClients() => _clientRepository.GetAll();
        public IEnumerable<Order> GetAllOrders() => _orderRepository.GetAll();
        public IEnumerable<Client> FindClient(IClientSearchStrategy strategy)
        {
            return _clientRepository.GetAll().Where(client => strategy.IsMatch(client));
        }
    }
    public class Notifier
    {
        public void OnClientadded(Client client)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[Уведомление]: Добавлен новый клиент '{client.Name}' c Email '{client.Email}'");
            Console.ResetColor();
        }
    }
    public class SearchClientByNameStrategy : IClientSearchStrategy
    {
        private readonly string _name;
        public SearchClientByNameStrategy(string name)
        {
            _name = name.ToLower();
        }
        public bool IsMatch(Client client)
        {
            return client.Name.ToLower().Contains(_name );
        }

    }
    public class SearchClientByIdStrategy : IClientSearchStrategy
    {
        private readonly int _id;
        public SearchClientByIdStrategy(int id) { _id = id; }
        public bool IsMatch(Client client) => client.Id == _id;
    }
    public class SearchClientByEmailStrategy : IClientSearchStrategy
    {
        private readonly string _email;
        public SearchClientByEmailStrategy(string email)
        {
            _email = email.ToLower();
        }
        public bool IsMatch(Client client)
        {
            return client.Email.ToLower().EndsWith(_email);
        }
    }
    public abstract class BaseReportGenerator
    {
        protected readonly IClientReader _clientReader;
        protected readonly IOrderReader _orderReader;
        protected BaseReportGenerator(IClientReader clientReader, IOrderReader orderReader)
        {
            _clientReader = clientReader;
            _orderReader = orderReader;
        }
        public void Generate() 
        {
            GenerateHeader();
            GenerateBody();
            GenerateFooter();
        }
        protected virtual void GenerateHeader()
        {
            Console.WriteLine("========================================");
            Console.WriteLine("===== ОТЧЕТ ПО СИСТЕМЕ CRM =============");
            Console.WriteLine("========================================");
        }
        protected virtual void GenerateFooter()
        {
            Console.WriteLine("========================================");
            Console.WriteLine($"== Отчет сгенерирован: {DateTime.Now}==");
            Console.WriteLine("========================================");
        }
        protected abstract void GenerateBody();
    }
    public class ClientListReport : BaseReportGenerator
    {
        public ClientListReport (IClientReader clientReader, IOrderReader orderReader) : base(clientReader, orderReader)
        {}
        protected override void GenerateBody()
        {
            Console.WriteLine("Список всех клиентов");
            var clients = _clientReader.GetAllClients();
            foreach (var item in clients)
            {
                Console.WriteLine($"ID: {item.Id}, Имя: {item.Name}, Email: {item.Email}");
            }
        }

    }
    public class OrderListReport : BaseReportGenerator
    {
        public OrderListReport(IClientReader clientReader, IOrderReader orderReader) : base(clientReader, orderReader)
        { }
        protected override void GenerateBody()
        {
            Console.WriteLine("Детальный отчёт");
            var clients = _clientReader.GetAllClients();
            var allOrders = _orderReader.GetAllOrders();
            
            foreach (var item in clients)
            {
                Console.WriteLine($"ID: {item.Id}, Имя: {item.Name}");
                var orders = allOrders.Where(o => o.ClientId == item.Id);
                if (orders.Any())
                {
                    foreach (var order in orders)
                    {
                        Console.WriteLine($"Заказ {order.Id}: Описание {order.Description}, Сумма {order.Amount}");
                    }
                }
                else
                {
                    Console.WriteLine("Нет заказов");
                }
            }
        }

    }
    public abstract class ReportGeneratorFactoring
    {
        public abstract BaseReportGenerator CreateGenerator(IClientReader clientReader, IOrderReader orderReader);
    }
    public class ClientListReportFactory : ReportGeneratorFactoring
    {
        public override BaseReportGenerator CreateGenerator(IClientReader clientReader, IOrderReader orderReader)
        {
            return new ClientListReport(clientReader, orderReader);
        }
    }
    public class OrderListReportFactory : ReportGeneratorFactoring
    {
        public override BaseReportGenerator CreateGenerator(IClientReader clientReader, IOrderReader orderReader)
        {
            return new OrderListReport(clientReader, orderReader);
        }
    }

}
