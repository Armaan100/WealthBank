import moneyBag from '../../assets/home/money-bag.webp'
import piggyBank from '../../assets/home/piggy-bank.png'
import cash from '../../assets/home/cash.png'

const HeroIllustration = () => {
  return (
    <div className="flex items-center gap-4 sm:gap-6">
      <img src={piggyBank} alt="" className="h-36 w-36 object-contain sm:h-44 sm:w-44" />
      <div className="flex flex-col gap-3 sm:gap-4">
        <img src={moneyBag} alt="" className="h-20 w-20 object-contain sm:h-24 sm:w-24" />
        <img src={cash} alt="" className="h-20 w-20 object-contain sm:h-24 sm:w-24" />
      </div>
    </div>
  )
}

export default HeroIllustration
